using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Unispect.Editor
{
    internal static class ActionAwaiter
    {
        private static MethodInfo Getter(Type type) => type.GetMethod("GetAwaiter",
            BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);

        private static bool CanAwait(Type type) =>
            typeof(Task).IsAssignableFrom(type) || Getter(type) != null;

        internal static string Unsupported(MethodInfo method)
        {
            if (method.ContainsGenericParameters)
                return "Open generic methods cannot be called.";
            if (method.IsDefined(typeof(AsyncStateMachineAttribute)) && !CanAwait(method.ReturnType))
                return "Return a Task or an awaitable so the inspector can track this async method.";
            if (typeof(IEnumerator).IsAssignableFrom(method.ReturnType))
                return "Use an awaitable instead of a coroutine.";
            return null;
        }

        internal static Exception Unwrap(Exception error)
        {
            while (error is TargetInvocationException && error.InnerException != null)
                error = error.InnerException;
            return error;
        }

        internal static Task Observe(Type returnType, object result)
        {
            if (result is Task task)
                return task;
            if (result == null)
                return CanAwait(returnType)
                    ? Task.FromException(new InvalidOperationException("The method returned a null awaitable."))
                    : Task.CompletedTask;

            // Ожидаем и потребляем результат ровно один раз, включая пуловые Awaitable и UniTask.
            MethodInfo getter = Getter(result.GetType());
            if (getter == null)
                return Task.CompletedTask;
            object awaiter = getter.Invoke(result, null);
            Type type = awaiter.GetType();
            MethodInfo getResult = type.GetMethod("GetResult", Type.EmptyTypes);
            PropertyInfo isCompleted = type.GetProperty("IsCompleted");
            if (!(awaiter is INotifyCompletion notify) || getResult == null || isCompleted?.PropertyType != typeof(bool))
                throw new InvalidOperationException($"Unsupported awaiter {type.Name}.");

            var completion = new TaskCompletionSource<bool>();
            if ((bool)isCompleted.GetValue(awaiter))
                Complete();
            else
                notify.OnCompleted(Complete);
            return completion.Task;

            void Complete()
            {
                try
                {
                    getResult.Invoke(awaiter, null);
                    completion.TrySetResult(true);
                }
                catch (Exception exception)
                {
                    Exception error = Unwrap(exception);
                    if (error is OperationCanceledException)
                        completion.TrySetCanceled();
                    else
                        completion.TrySetException(error);
                }
            }
        }
    }
}

using System.Threading;
using System.Threading.Tasks;
using UnityEditor;

namespace Unispect.Editor
{
    public static partial class UnispectValidator
    {
        /// <summary>Синхронно проверяет объекты в главном потоке редактора.</summary>
        public static ValidationReport Scan(ValidationOptions options = null,
            CancellationToken cancellationToken = default)
        {
            using var scan = new ValidationScan(options ?? new ValidationOptions(), cancellationToken);
            while (!scan.Step(int.MaxValue)) { }
            return scan.Report;
        }

        /// <summary>Выполняет проверку частями между обновлениями редактора. Вызывайте из главного потока.</summary>
        public static Task<ValidationReport> ScanAsync(ValidationOptions options = null,
            CancellationToken cancellationToken = default)
        {
            var scan = new ValidationScan(options ?? new ValidationOptions(), cancellationToken);
            var completion = new TaskCompletionSource<ValidationReport>();

            void Stop()
            {
                EditorApplication.update -= Tick;
                EditorApplication.playModeStateChanged -= OnPlayMode;
                AssemblyReloadEvents.beforeAssemblyReload -= Stop;
                EditorApplication.quitting -= Stop;
                scan.Dispose();
                completion.TrySetResult(scan.Report);
            }

            void Tick()
            {
                if (scan.Step(8))
                    Stop();
            }

            void OnPlayMode(PlayModeStateChange _) => Stop();

            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayMode;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            return completion.Task;
        }
    }
}

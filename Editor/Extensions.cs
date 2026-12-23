using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    public readonly struct InspectionContext
    {
        private readonly MemberNode _node;
        internal InspectionContext(MemberNode node) => _node = node;

        public MemberInfo Member => _node.Member;
        public string Label => _node.Label;
        public string Path => _node.Path;
        public Type ValueType => _node.ValueType;
        public bool Mixed => _node.IsMixed;
        public IReadOnlyList<Object> Targets => _node.Targets;
        public SerializedProperty Property => _node.Property;
        public object Read(int target = 0) => _node.Read(target);
        public object Owner(int target = 0) => _node.Owner(target);
        public void Set(Func<int, object> values, string undoName) => _node.Set(values, undoName);
        public void Refresh() => _node.Session.Refresh();
        public void Track(VisualElement element, Action callback) => _node.Session.BindRefresh(element, callback);
    }

    // Конкретные классы с конструктором без параметров обнаруживаются через TypeCache.
    // Один экземпляр обслуживает разные инспекторы. Состояние поля храните в его VisualElement.
    public abstract class InspectorDrawer
    {
        public virtual int Order => 0;
        public abstract bool Supports(MemberInfo member, Type valueType);
        public abstract VisualElement Create(InspectionContext context, Func<VisualElement> next);
    }

    public abstract class AttributeDrawer<T> : InspectorDrawer where T : Attribute
    {
        public sealed override bool Supports(MemberInfo member, Type valueType) => MemberCache.Get<T>(member) != null;

        public sealed override VisualElement Create(InspectionContext context, Func<VisualElement> next) =>
            Create(context, MemberCache.Get<T>(context.Member), next);

        public abstract VisualElement Create(InspectionContext context, T attribute, Func<VisualElement> next);
    }

    public abstract class InspectorProcessor
    {
        public abstract void Process(InspectionContext context, VisualElement field);
    }

    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    internal static partial class Extensions
    {
        private static InspectorDrawer[] _drawers;
        private static InspectorProcessor[] _processors;

        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void Reset()
        {
            _drawers = null;
            _processors = null;
        }

        private static IEnumerable<T> Create<T>()
        {
            foreach (var type in TypeCache.GetTypesDerivedFrom<T>().OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                if (type.IsAbstract || type.ContainsGenericParameters || type.GetConstructor(Type.EmptyTypes) == null)
                    continue;
                T instance;
                try { instance = (T)Activator.CreateInstance(type); }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogException(ex);
                    continue;
                }
                yield return instance;
            }
        }

        internal static VisualElement Draw(MemberNode node, Func<VisualElement> fallback, List<string> chain)
        {
            _drawers ??= Create<InspectorDrawer>().OrderBy(x => x.Order).ToArray();
            _processors ??= Create<InspectorProcessor>().ToArray();
            var context = new InspectionContext(node);
            VisualElement Next(int index)
            {
                for (int i = index; i < _drawers.Length; ++i)
                {
                    var drawer = _drawers[i];
                    if (!drawer.Supports(node.Member, node.ValueType)) continue;
                    chain?.Add(drawer.GetType().Name);
                    int next = i + 1;
                    VisualElement inner = null;
                    VisualElement Continue() => inner ??= Next(next);
                    return drawer.Create(context, Continue) ?? Continue();
                }
                var field = fallback();
                chain?.Add(field.GetType().Name);
                return field;
            }

            var result = Next(0);
            foreach (var processor in _processors) processor.Process(context, result);
            return result;
        }
    }
}

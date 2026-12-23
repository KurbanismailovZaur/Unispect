using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed class InspectorSession : IDisposable
    {
        private readonly InspectorSearch _search;
        private readonly InlineValidation _validation;
        private bool _pending;
        private bool _disposed;
        private string _change;
        private bool _attached;

        internal SerializedObject SerializedObject { get; }
        internal Object[] Targets { get; }
        internal bool Alive => !_disposed && Targets.Length > 0 && Targets.All(x => x);
        internal bool Decorated { get; }
        internal bool HasLargeCollection { get; set; }
        internal string Query { get; private set; } = "";
        internal string RevealPath { get; private set; }
        internal event Action Refreshed;
        internal event Action SearchChanged;
        internal event Action<string> Navigated;
        internal IReadOnlyList<Object> Context { get; }

        internal InspectorSession(SerializedObject serializedObject) : this(serializedObject, Array.Empty<Object>()) { }

        internal InspectorSession(SerializedObject serializedObject, IReadOnlyList<Object> ancestors)
        {
            SerializedObject = serializedObject ?? throw new ArgumentNullException(nameof(serializedObject));
            Targets = serializedObject.targetObjects;
            Context = ancestors.Concat(Targets).ToArray();
            _search = new InspectorSearch(this);
            _validation = new InlineValidation(this);
            if (!Alive) return;
            Decorated = InspectorRenderer.HasAttributes(Targets[0].GetType());
            _validation.Update(null);
        }

        internal void Attach()
        {
            if (_attached || !Alive) return;
            _attached = true;
            Undo.undoRedoPerformed += Refresh;
            EditorApplication.playModeStateChanged += OnPlayMode;
            IgnoredWarnings.instance.Changed += Refresh;
            InspectorNavigation.Requested += OnReveal;
            InspectorNavigation.Consume(this);
        }

        internal void Detach()
        {
            if (!_attached) return;
            _attached = false;
            Undo.undoRedoPerformed -= Refresh;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            IgnoredWarnings.instance.Changed -= Refresh;
            InspectorNavigation.Requested -= OnReveal;
            CancelRefresh();
        }

        public void Dispose()
        {
            _disposed = true;
            Detach();
            CancelRefresh();
            Refreshed = null;
            SearchChanged = null;
            Navigated = null;
        }

        private void OnPlayMode(PlayModeStateChange state)
        {
            CancelRefresh();
            _change = null;
            if (state is PlayModeStateChange.EnteredEditMode or PlayModeStateChange.EnteredPlayMode)
                Flush();
        }

        internal MemberNode Root(MemberInfo member) => new(this, member);

        internal VisualElement Draw(MemberNode node, bool compact = false) => InspectorRenderer.Draw(node, compact);
        internal VisualElement Children(MemberNode node, bool inline = false) =>
            InspectorRenderer.Children(this, node, inline);

        internal bool HasErrors(string path) => _validation.HasErrors(path);
        internal void AddIssues(MemberNode node, VisualElement host) => _validation.Add(node, host);
        internal void SetGroup(string path, params string[] labels) => _search.SetGroup(path, labels);
        internal bool Matches(MemberNode node) => _search.Matches(node);
        internal bool[] MatchingRows(CollectionModel model) => _search.Rows(model);
        internal bool IsRevealed(string path) => !string.IsNullOrEmpty(RevealPath) &&
            (RevealPath == path || RevealPath.StartsWith(path + ".", StringComparison.Ordinal));

        internal void EndReveal() => RevealPath = null;

        internal void Search(string query)
        {
            var next = query?.Trim() ?? "";
            if (next == Query && RevealPath == null) return;
            Query = next;
            RevealPath = null;
            UpdateView();
        }

        internal void OnReveal(Object target, string path)
        {
            if (!Alive || !Targets.Contains(target)) return;
            Query = "";
            RevealPath = path;
            UpdateView();
            Navigated?.Invoke(path);
        }

        private void UpdateView()
        {
            _search.Clear();
            SearchChanged?.Invoke();
            Dispatch();
        }

        internal void Refresh() => Refresh(null);

        internal void TrackExternalChange()
        {
            if (!_pending) Refresh();
        }

        internal void Refresh(string path)
        {
            if (!Alive) return;
            if (_pending)
            {
                if (_change != path) _change = null;
                return;
            }
            _change = path;
            _pending = true;
            EditorApplication.update += Flush;
        }

        private void CancelRefresh()
        {
            if (!_pending) return;
            EditorApplication.update -= Flush;
            _pending = false;
        }

        internal void Flush()
        {
            CancelRefresh();
            if (!Alive || !SerializedObject.targetObject) return;
            if (!SerializedObject.hasModifiedProperties) SerializedObject.UpdateIfRequiredOrScript();
            _search.Clear();
            _validation.Update(_change);
            _change = null;
            Dispatch();
        }

        private void Dispatch()
        {
            if (Refreshed == null) return;
            foreach (var action in Refreshed.GetInvocationList())
            {
                try { ((Action)action)(); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }

        internal void BindRefresh(VisualElement element, Action callback)
        {
            void Invoke()
            {
                // Контейнер может быть удалён предыдущим обработчиком при перестроении коллекции.
                if (element.panel != null && Alive) callback();
            }

            callback();
            element.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                if (evt.target != element) return;
                Refreshed -= Invoke;
                Refreshed += Invoke;
            });
            element.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                if (evt.target == element) Refreshed -= Invoke;
            });
            if (element.panel != null) Refreshed += Invoke;
        }
    }
}

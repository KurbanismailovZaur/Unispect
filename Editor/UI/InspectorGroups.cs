using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal static class InspectorGroups
    {
        private sealed class Section
        {
            private readonly Dictionary<string, Section> _groups = new();
            private readonly List<(string tab, object item)> _entries = new();
            private readonly string _name;
            private readonly string _title;
            private readonly string _toggle;
            private readonly string _key;
            private readonly bool _expanded;
            private readonly GroupLayout _layout;
            private readonly InspectorSession _session;

            internal Section(InspectorSession session, string key, string name = "", GroupAttribute group = null,
                DeclareGroupAttribute declaration = null)
            {
                _session = session;
                _key = key;
                _name = name;
                _title = declaration?.Title ?? name;
                _toggle = declaration?.Toggle;
                _expanded = declaration?.Expanded ?? group?.Expanded ?? false;
                _layout = declaration?.Layout ?? group?.Layout ?? GroupLayout.Box;
            }

            internal void Add(MemberNode node, GroupAttribute group, Dictionary<string, DeclareGroupAttribute> declarations)
            {
                var section = this;
                var path = "";
                if (group != null)
                {
                    foreach (var segment in (group.Name ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries))
                    {
                        path = string.IsNullOrEmpty(path) ? segment : path + "/" + segment;
                        if (!section._groups.TryGetValue(segment, out var child))
                        {
                            declarations.TryGetValue(path, out var declaration);
                            child = new Section(_session, _key + "/" + path, segment, group, declaration);
                            section._groups.Add(segment, child);
                            section._entries.Add((null, child));
                        }
                        section = child;
                    }
                }

                _session.SetGroup(node.Path, group?.Name, section._title, node.Get<TabAttribute>()?.Name ?? group?.Tab);
                section._entries.Add((node.Get<TabAttribute>()?.Name ?? group?.Tab, node));
            }

            private IEnumerable<MemberNode> Nodes() => _entries.SelectMany(e => e.item is Section group
                ? group.Nodes() : new[] {(MemberNode)e.item});

            internal VisualElement Render(bool inline = false)
            {
                var root = new VisualElement();
                var body = root;
                var layout = _name == "" ? (inline ? GroupLayout.Horizontal : GroupLayout.Vertical) : _layout;
                var nodes = Nodes().ToArray();
                var first = nodes.FirstOrDefault();
                if (first == null) return root;
                Func<bool> syncToggle = null;

                if (layout is GroupLayout.Box or GroupLayout.Tabs or GroupLayout.Toggle or GroupLayout.Foldout)
                {
                    root.AddToClassList("usp-card");
                    root.AddToClassList("usp-group");
                    if (layout == GroupLayout.Foldout)
                    {
                        var foldout = new Foldout {text = first.Resolve(_title), name = "usp-foldout:" + _name};
                        root.Add(foldout);
                        body = foldout;
                        foldout.RegisterValueChangedCallback(evt =>
                        {
                            if (evt.target == foldout && _session.Query == "")
                            {
                                _session.EndReveal();
                                SessionState.SetBool(_key, evt.newValue);
                            }
                        });
                        _session.BindRefresh(root, () => foldout.SetValueWithoutNotify(
                            _session.Query != "" || nodes.Any(n => _session.IsRevealed(n.Path)) ||
                            SessionState.GetBool(_key, _expanded)));
                    }
                    else if (layout == GroupLayout.Toggle)
                    {
                        var toggleName = _toggle ?? _name;
                        var field = MemberCache.Resolve(first.Owner(0)?.GetType(), toggleName);
                        body = Theme.Box("usp-pad");
                        if (field == null || MemberCache.TypeOf(field) != typeof(bool) || field is MethodInfo)
                            root.Add(new HelpBox($"Expected a boolean member '{toggleName}'.", HelpBoxMessageType.Error));
                        else
                        {
                            var node = nodes.FirstOrDefault(n => n.Member == field) ??
                                first.Parent?.Child(field) ?? _session.Root(field);
                            foreach (var child in nodes)
                                if (child != node) child.RequireToggle(node);
                            var toggle = new Toggle(first.Resolve(_title)) {name = "usp-toggle:" + node.Path};
                            toggle.AddToClassList("usp-group-head");
                            root.Add(toggle);
                            _session.AddIssues(node, root);
                            bool SyncToggle()
                            {
                                var state = Conditions.Evaluate(node, requireWritable: false);
                                toggle.SetEnabled(node.CanWrite && state.Enabled);
                                toggle.tooltip = state.Reason ?? "";
                                toggle.SetValueWithoutNotify((bool)node.Read(0));
                                toggle.showMixedValue = node.IsMixed;
                                body.SetEnabled(state.Enabled && !toggle.showMixedValue && toggle.value);
                                return state.Visible;
                            }
                            toggle.RegisterValueChangedCallback(evt =>
                            {
                                if (!_session.Alive || evt.target != toggle) return;
                                // Данные могут измениться между отрисовкой и кликом.
                                if (toggle.enabledInHierarchy && Conditions.Evaluate(node).Enabled)
                                    node.Set(_ => evt.newValue, "Toggle " + _name);
                                SyncToggle();
                            });
                            syncToggle = SyncToggle;
                        }
                        root.Add(body);
                    }
                    else
                    {
                        if (layout != GroupLayout.Tabs && _title != "")
                        {
                            var label = Theme.Label(first.Resolve(_title), "usp-group-head");
                            root.Add(label);
                            if (_title.StartsWith("$"))
                                _session.BindRefresh(label, () => label.text = first.Resolve(_title));
                        }
                        body = Theme.Box("usp-pad");
                        root.Add(body);
                    }
                }

                if (layout == GroupLayout.Horizontal) body.AddToClassList("usp-segments");
                if (layout == GroupLayout.Tabs) Tabs(root, body);
                else
                {
                    foreach (var (_, item) in _entries)
                    {
                        if (layout == GroupLayout.Toggle && item is MemberNode n &&
                            n.Member?.Name == (_toggle ?? _name)) continue;
                        var child = Build(item, inline);
                        if (layout == GroupLayout.Horizontal)
                        {
                            child.style.flexGrow = 1;
                            child.style.flexBasis = inline ? 64 : 135;
                            child.style.minWidth = 45;
                        }
                        body.Add(child);
                    }
                }

                if (_name != "")
                {
                    _session.BindRefresh(root, () => root.style.display =
                        (syncToggle == null || syncToggle() || nodes.Any(n => _session.IsRevealed(n.Path))) &&
                        (_session.Query.Length == 0 || nodes.Any(_session.Matches)) ? DisplayStyle.Flex : DisplayStyle.None);
                }
                return root;
            }

            private VisualElement Build(object item, bool inline) => item is Section group
                ? group.Render() : _session.Draw((MemberNode)item, inline);

            private void Tabs(VisualElement root, VisualElement body)
            {
                var bar = Theme.Box("usp-segments");
                bar.AddToClassList("usp-tabstrip");
                root.Insert(0, bar);
                var tabs = new List<(string name, Button button, VisualElement page, MemberNode[] nodes)>();
                var selected = SessionState.GetString(_key, "");
                void Select(string name)
                {
                    _session.EndReveal();
                    selected = name;
                    SessionState.SetString(_key, name);
                    Sync();
                }

                void Sync()
                {
                    var reveal = tabs.Find(t => t.nodes.Any(n => _session.IsRevealed(n.Path)));
                    string active = reveal.name ?? selected;
                    if (!tabs.Any(t => t.name == active)) active = tabs[0].name;
                    foreach (var tab in tabs)
                    {
                        bool search = _session.Query.Length > 0;
                        bool show = search ? tab.nodes.Any(_session.Matches) : tab.name == active;
                        tab.button.EnableInClassList("usp-selected", show);
                        tab.button.SetEnabled(!search);
                        tab.page.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                    }
                }

                foreach (var entries in _entries.GroupBy(e => e.tab ?? "General"))
                {
                    string name = entries.Key;
                    var button = new Button(() => Select(name)) {text = name};
                    button.AddToClassList("usp-segment");
                    bar.Add(button);
                    var page = new VisualElement();
                    body.Add(page);
                    foreach (var entry in entries) page.Add(Build(entry.item, false));
                    tabs.Add((name, button, page, entries.SelectMany(e => e.item is Section group
                        ? group.Nodes() : new[] {(MemberNode)e.item}).ToArray()));
                }
                _session.BindRefresh(bar, Sync);
            }
        }

        internal static VisualElement Build(InspectorSession session, Type type, MemberNode parent,
            IEnumerable<MemberNode> nodes, bool inline)
        {
            var key = $"Unispect.{type.AssemblyQualifiedName}.{parent?.Path}";
            var root = new Section(session, key);
            var declarations = new Dictionary<string, DeclareGroupAttribute>();
            foreach (var declaration in type.GetCustomAttributes<DeclareGroupAttribute>(true))
                if (!string.IsNullOrWhiteSpace(declaration.Name)) declarations[declaration.Name] = declaration;
            GroupAttribute current = null;
            foreach (var node in nodes)
            {
                var next = node.Get<GroupNextAttribute>();
                if (next != null) current = string.IsNullOrEmpty(next.Name) ? null : new GroupAttribute(next.Name);
                root.Add(node, node.Get<GroupAttribute>() ?? current, declarations);
            }
            return root.Render(inline);
        }
    }
}

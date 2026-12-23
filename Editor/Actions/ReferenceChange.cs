using System;
using System.Collections.Generic;
using System.Linq;

namespace Unispect.Editor
{
    internal sealed class ReferenceChange
    {
        private readonly MemberNode _node;
        private readonly Type _type;
        private readonly bool _keep;
        private readonly MissingReference _missing;
        private readonly ReferenceTransfer[] _plans;
        private readonly Type[] _sources;

        internal bool Unchanged => _plans.All(plan => plan.Unchanged);
        internal List<string> Kept { get; } = new();
        internal List<string> Lost { get; } = new();

        internal ReferenceChange(MemberNode node, Type type, bool keep, MissingReference missing = null)
        {
            bool managed = node.IsManaged;
            if (type != null && !ReferenceTypes.IsValid(type, node.ValueType, managed))
                throw new InvalidOperationException("The selected type is incompatible.");
            if (missing != null && (node.Count != 1 || node.Read(0) != null || type == null))
                throw new InvalidOperationException("Select a single empty reference to recover data.");

            _node = node;
            _type = type;
            _keep = keep;
            _missing = missing;
            _plans = new ReferenceTransfer[node.Count];
            _sources = new Type[node.Count];
            for (int i = 0; i < node.Count; i++)
            {
                object source = node.Read(i);
                _sources[i] = source?.GetType();
                var plan = new ReferenceTransfer(source, type, managed, keep, missing);
                _plans[i] = plan;
                string prefix = node.Count == 1 ? "" : $"#{i + 1} {node.Targets[i].name} · ";
                Kept.AddRange(plan.Kept.Select(name => prefix + name));
                Lost.AddRange(plan.Lost.Select(name => prefix + name));
            }
        }

        internal void Apply() => Apply(false);

        internal void Apply(bool discardMissing)
        {
            if (Unchanged)
                return;
            _node.CheckPicker();
            if (_type != null && !ReferenceTypes.Available(_node).Any(choice => choice.Type == _type))
                throw new InvalidOperationException("The selected type is no longer available.");
            if (_missing != null && !MissingReference.Find(_node, 0).Any(_missing.SameAs))
                throw new InvalidOperationException("The missing data has changed. Reopen this picker.");
            if (_missing != null && Lost.Count > 0 && !discardMissing)
                throw new InvalidOperationException("Review the unrecovered fields before replacing this reference.");
            if (_missing == null && _node.IsManaged && !discardMissing)
                for (int i = 0; i < _node.Count; i++)
                    if (_node.Read(i) == null && MissingReference.Find(_node, i).Length > 0)
                        throw new InvalidOperationException("Missing data detected. Reopen the picker to review it.");

            // Не перезаписываем данные, если за время выбора изменился состав полей.
            var latest = new ReferenceChange(_node, _type, _keep, _missing);
            if (!_sources.SequenceEqual(latest._sources) || !Lost.SequenceEqual(latest.Lost) ||
                !Kept.SequenceEqual(latest.Kept) ||
                _plans.Where((plan, index) => !plan.SameSource(latest._plans[index])).Any())
                throw new InvalidOperationException("The reference has changed. Review the new values first.");
            if (_missing != null && Kept.Count == 0)
                throw new InvalidOperationException("No compatible fields to recover.");

            // Если один из конструкторов завершится с ошибкой, ни одна цель не изменится.
            object[] values = latest._plans.Select(plan => plan.Create()).ToArray();
            _node.CheckPicker();
            if (!_node.Set(index => values[index], _missing != null ? "Recover reference" : "Change reference type"))
                throw new InvalidOperationException("The field is no longer editable.");
            _missing?.CompleteRecovery(_node);
        }
    }
}

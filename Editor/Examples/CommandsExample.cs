using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Unispect.Examples
{
    [HideMonoScript]
    internal sealed class CommandsExample : ScriptableObject
    {
        [InlineButton(nameof(Increment), "+ 1")]
        public int count = 3;

        [ShowInInspector, DisplayAsString]
        public string LastRun { get; private set; } = "Idle";

        private void Increment() => count++;

        [Button("Add")]
        private void Add(int amount = 5) => count += amount;

        [Button("Run task")]
        private async Task RunTaskAsync(CancellationToken token, IProgress<float> progress)
        {
            for (int step = 1; step <= 40; step++)
            {
                await Task.Delay(100, token);
                progress.Report(step / 40f);
            }
            if (this) LastRun = "Task finished";
        }

        [Button("Clear count", Confirm = "Set the counter to zero?")]
        private void ClearCount() => count = 0;
    }
}

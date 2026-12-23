using System.Collections.Generic;
using UnityEngine;

namespace Unispect.Examples
{
    [HideMonoScript]
    internal sealed class ChecksExample : ScriptableObject
    {
        [Required]
        public string title = "";

        [ValidateInput(nameof(CheckPrice))]
        public int price = -5;

        [MinCount(2), MaxCount(5), Unique, ListDrawerSettings]
        public List<string> ids = new() {"ivy", "pine", "ivy"};

        private ValidationResult CheckPrice() => price >= 0
            ? ValidationResult.Valid
            : ValidationResult.Error("Price must be zero or greater.").WithFix(() => price = 0, "Set to zero");
    }
}

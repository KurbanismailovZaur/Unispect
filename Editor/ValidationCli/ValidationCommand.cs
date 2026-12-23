using System;
using System.Threading.Tasks;
using Unity.Pipeline.Commands;

namespace Unispect.Editor
{
    internal static class ValidationCommand
    {
        private static string[] Paths(string input) =>
            (input ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

        [CliGroupCommand("unispect", "Validate Unity objects without applying fixes.", Effect = CommandEffect.ReadOnly)]
        internal static async Task<ExitCode> Validate(CommandContext cmd,
            [CliArg("scope", "project, selection, open-scenes, assets, prefabs, scenes or changed")]
            string scope = "project",
            [CliArg("root", "Asset file or folder to scan")] string root = "Assets",
            [CliArg("exclude", "Semicolon-separated files or folders to skip")] string exclude = "",
            [CliArg("paths", "Semicolon-separated changed files or folders")] string paths = "",
            [CliArg("global-id", "Validate one GlobalObjectId")] string globalId = "",
            [CliArg("fail-on-warnings", "Return failure for warnings as well as errors")] bool failOnWarnings = false)
        {
            if (!Enum.TryParse(scope.Replace("-", ""), true, out ValidationScope mode) ||
                !Enum.IsDefined(typeof(ValidationScope), mode))
            {
                cmd.Log.Error("Unknown validation scope.");
                return ExitCode.InvalidUsage;
            }
            if (!string.IsNullOrEmpty(globalId) && !string.IsNullOrEmpty(paths) ||
                (!string.IsNullOrEmpty(globalId) || !string.IsNullOrEmpty(paths)) &&
                mode is ValidationScope.Selection or ValidationScope.OpenScenes)
            {
                cmd.Log.Error("Use one of --global-id, --paths, --scope selection or --scope open-scenes.");
                return ExitCode.InvalidUsage;
            }

            var options = new ValidationOptions
            {
                Scope = mode,
                Root = root,
                Exclusions = Paths(exclude),
                Paths = Paths(paths),
                GlobalId = globalId,
                FailOnWarnings = failOnWarnings
            };
            ValidationReport report = await UnispectValidator.ScanAsync(options, cmd.CancellationToken);
            cmd.CancellationToken.ThrowIfCancellationRequested();
            cmd.Result.Write(report.ToData());
            if (report.Status == ValidationStatus.Passed)
                return ExitCode.Success;
            if (report.Status == ValidationStatus.Cancelled)
                return ExitCode.Cancelled;
            cmd.Log.Error($"Validation {report.Status}. {report.Errors} errors, {report.Warnings} warnings.");
            return ExitCode.Failed;
        }
    }
}

using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.ViewModels.Rules;
using Veil.Core.Model;

namespace Veil.App.Tests.ViewModels.Rules;

/// <summary>Creates the rule form with a clock the test moves by hand.</summary>
internal static class RuleEditorHarness
{
    public static RuleEditorViewModel Add(ManualTimeProvider? time = null, params string[] takenNames) =>
        new(null, takenNames, time ?? new ManualTimeProvider(), NullLogger.Instance);

    public static RuleEditorViewModel Edit(Rule rule, ManualTimeProvider? time = null, params string[] takenNames) =>
        new(rule, takenNames, time ?? new ManualTimeProvider(), NullLogger.Instance);
}

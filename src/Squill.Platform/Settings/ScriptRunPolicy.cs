namespace Squill.Platform.Settings;

/// <summary>What running a whole script does when a statement fails.</summary>
public enum ScriptRunPolicy
{
    /// <summary>The first failure ends the run; the remaining statements are skipped.</summary>
    Stop,

    /// <summary>A failure is reported and the run goes on with the next statement.</summary>
    Continue,

    /// <summary>Each failure asks whether to continue, stop or continue without asking again.</summary>
    Ask,
}

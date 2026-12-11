namespace Squill.Presentation.Query;

/// <summary>The answer to the question asked when a statement of a script fails under <see cref="Squill.Platform.Settings.ScriptRunPolicy.Ask"/>.</summary>
public enum ScriptErrorChoice
{
    /// <summary>Skip the failed statement and run the next one.</summary>
    Continue,

    /// <summary>End the run.</summary>
    Stop,

    /// <summary>Run the next statement, and every following failure is skipped without asking.</summary>
    ContinueAlways,
}

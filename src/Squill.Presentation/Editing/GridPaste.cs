namespace Squill.Presentation.Editing;

/// <summary>The paste flow shared by the grid canvases: a short text pastes at once, a long one runs with the busy state raised.</summary>
public static class GridPaste
{
    /// <summary>Pastes a text into the grid and shows the error, if any.</summary>
    /// <param name="edit">The edit controller of the grid.</param>
    /// <param name="text">The clipboard text.</param>
    /// <param name="setBusy">Called with <see langword="true"/> before and <see langword="false"/> after a long paste.</param>
    /// <param name="dialogs">Where the error is shown; <see langword="null"/> drops it.</param>
    /// <returns>A task that completes when the paste and the error display are done.</returns>
    public static async Task RunAsync(GridEditController edit, string text, Action<bool> setBusy, IDialogService? dialogs)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(setBusy);
        string? error;
        if (LongPaste.IsLong(text))
        {
            setBusy(true);
            try
            {
                error = await edit.PasteAsync(text, CancellationToken.None);
            }
            finally
            {
                setBusy(false);
            }
        }
        else
        {
            error = edit.Paste(text);
        }

        if (error is not null && dialogs is not null)
        {
            await dialogs.ShowErrorAsync(Localization.UiText.Get("results.paste"), error);
        }
    }
}

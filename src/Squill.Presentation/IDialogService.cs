using Squill.Presentation.Query;
using Squill.Presentation.Safety;

namespace Squill.Presentation;

/// <summary>Modal dialogs that view-models request without knowing the UI framework.</summary>
public interface IDialogService
{
    /// <summary>Asks the user to confirm an action.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">Question shown to the user.</param>
    /// <returns><see langword="true"/> when the user confirmed.</returns>
    ValueTask<bool> ConfirmAsync(string title, string message);

    /// <summary>Asks the user for a line of text.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">Prompt shown to the user.</param>
    /// <param name="initial">Initial value of the input, if any.</param>
    /// <returns>The entered text, or <see langword="null"/> when cancelled.</returns>
    ValueTask<string?> PromptAsync(string title, string message, string? initial);

    /// <summary>Asks the user where to save a file.</summary>
    /// <param name="suggestedName">Suggested file name without extension.</param>
    /// <param name="extension">File extension without the leading dot.</param>
    /// <returns>The chosen path, or <see langword="null"/> when cancelled.</returns>
    ValueTask<string?> PickSaveFileAsync(string suggestedName, string extension);

    /// <summary>Shows an error message.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">Error text.</param>
    ValueTask ShowErrorAsync(string title, string message);

    /// <summary>Asks whether to trust the host key an SSH server presented for the first time.</summary>
    /// <param name="request">The host, port, algorithm and fingerprint of the key.</param>
    /// <returns><see langword="true"/> to trust the key and remember it.</returns>
    ValueTask<bool> ConfirmSshHostKeyAsync(Squill.Platform.Ssh.SshHostKeyRequest request);

    /// <summary>Asks the production confirmation (mockup M15) before a modifying statement is sent to a production connection.</summary>
    /// <param name="request">The localized content; the head draws it and adds nothing.</param>
    /// <returns>Whether the user confirmed and whether the transaction option was checked.</returns>
    ValueTask<ProductionConfirmationResult> ConfirmProductionAsync(ProductionConfirmationRequest request);

    /// <summary>Asks what to do with an open transaction before the session is closed or changed.</summary>
    /// <param name="request">The localized question.</param>
    /// <returns>The choice; <see cref="TransactionChoice.Cancel"/> when the dialog was dismissed.</returns>
    ValueTask<TransactionChoice> AskTransactionAsync(TransactionCloseRequest request);

    /// <summary>Asks the user to choose an existing file to read.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="extensions">Accepted file extensions without the leading dot.</param>
    /// <returns>The chosen path, or <see langword="null"/> when cancelled. The default implementation, kept until the heads draw the import wizard, cancels.</returns>
    ValueTask<string?> PickOpenFileAsync(string title, IReadOnlyList<string> extensions) => ValueTask.FromResult<string?>(null);

    /// <summary>Asks the user to choose an existing folder.</summary>
    /// <param name="title">Dialog title.</param>
    /// <returns>The chosen folder path, or <see langword="null"/> when cancelled.</returns>
    ValueTask<string?> PickFolderAsync(string title) => ValueTask.FromResult<string?>(null);

    /// <summary>Shows the import wizard in its own modal window and returns when it is closed.</summary>
    /// <param name="wizard">The wizard to draw. The default implementation, kept until the heads draw it, shows nothing.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    ValueTask ShowImportWizardAsync(Import.ImportWizardViewModel wizard) => ValueTask.CompletedTask;

    /// <summary>Shows the test data generator in its own modal window and returns when it is closed.</summary>
    /// <param name="testData">The view-model to draw. The default implementation, kept until the heads draw it, shows nothing.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    ValueTask ShowTestDataAsync(TestData.TestDataViewModel testData) => ValueTask.CompletedTask;

    /// <summary>Shows the dump or export DDL dialog in its own modal window and returns when it is closed.</summary>
    /// <param name="dump">The view-model to draw. The default implementation, kept until the heads draw it, shows nothing.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    ValueTask ShowDumpAsync(Dump.DumpDialogViewModel dump) => ValueTask.CompletedTask;

    /// <summary>Shows the restore dialog in its own modal window and returns when it is closed.</summary>
    /// <param name="restore">The view-model to draw. The default implementation, kept until the heads draw it, shows nothing.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    ValueTask ShowRestoreAsync(Restore.RestoreDialogViewModel restore) => ValueTask.CompletedTask;

    /// <summary>Asks for the database password of a profile whose password source is "ask"; the head masks the input.</summary>
    /// <param name="profileName">Name of the profile, shown in the prompt.</param>
    /// <returns>The entered password, or <see langword="null"/> when cancelled. The default implementation, kept until the heads draw the prompt, cancels.</returns>
    ValueTask<string?> PromptPasswordAsync(string profileName) => ValueTask.FromResult<string?>(null);

    /// <summary>Shows the rename refactoring dialog (new name, scopes, preview) in a modal window and returns when it is closed.</summary>
    /// <param name="rename">The view-model to draw. The default implementation, kept until the heads draw it, shows nothing.</param>
    /// <returns>A task that completes when the dialog is closed.</returns>
    ValueTask ShowRenameAsync(Refactoring.RenameRefactoringViewModel rename) => ValueTask.CompletedTask;

    /// <summary>Asks whether to save a script file with unsaved changes before it is closed.</summary>
    /// <param name="fileName">Name of the file, shown in the question.</param>
    /// <returns>The choice. The default implementation, kept until the heads draw the question, cancels.</returns>
    ValueTask<Query.SaveChoice> AskSaveChangesAsync(string fileName) => ValueTask.FromResult(Query.SaveChoice.Cancel);

    /// <summary>Asks what a script run does after a failed statement, under the <c>Ask</c> policy.</summary>
    /// <param name="statement">The first line of the failed statement.</param>
    /// <param name="message">The error message.</param>
    /// <returns>The choice. The default implementation, kept until the heads draw the question, stops the run.</returns>
    ValueTask<Query.ScriptErrorChoice> AskScriptErrorAsync(string statement, string message) => ValueTask.FromResult(Query.ScriptErrorChoice.Stop);

    /// <summary>Shows a licence text in a scrollable read-only box with accept and decline buttons.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="text">The licence, shown unchanged.</param>
    /// <returns><see langword="true"/> when the user accepted. The default implementation declines.</returns>
    ValueTask<bool> ConfirmLicenceAsync(string title, string text) => ValueTask.FromResult(false);

    /// <summary>Shows the DBeaver import preview in a modal window and returns when it is closed.</summary>
    /// <param name="import">The view-model to draw. The default implementation, kept until the heads draw it, shows nothing.</param>
    /// <returns>A task that completes when the window is closed.</returns>
    ValueTask ShowDBeaverImportAsync(Connections.DBeaverImportViewModel import) => ValueTask.CompletedTask;
}

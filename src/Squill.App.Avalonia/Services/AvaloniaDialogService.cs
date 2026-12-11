using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Squill.Presentation;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;

namespace Squill.App.Avalonia.Services;

/// <summary>Modal dialogs built from plain Avalonia windows, owned by the main window.</summary>
internal sealed class AvaloniaDialogService : IDialogService
{
    // The window in front owns the dialog: with the connection editor open (modal over the main window), a dialog it raises must not open under it.
    private static Window? Owner =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows.LastOrDefault(w => w.IsVisible && w.IsActive) ?? desktop.MainWindow
            : null;

    /// <inheritdoc />
    public async ValueTask<bool> ConfirmAsync(string title, string message) =>
        await ShowAsync(title, message, null, (UiText.Get("dialog.ok"), true), (UiText.Get("dialog.cancel"), false)) is true;

    /// <inheritdoc />
    public async ValueTask<bool> ConfirmLicenceAsync(string title, string text) =>
        await ShowAsync(title, "", new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true, Height = 420, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap }, (UiText.Get("ibmLicence.accept"), true), (UiText.Get("ibmLicence.decline"), false)) is true;

    /// <inheritdoc />
    public async ValueTask<bool> ConfirmSshHostKeyAsync(Squill.Platform.Ssh.SshHostKeyRequest request) =>
        Owner is { } owner && await Views.SshHostKeyWindow.ShowAsync(owner, request);

    /// <inheritdoc />
    public async ValueTask<Squill.Presentation.Safety.ProductionConfirmationResult> ConfirmProductionAsync(Squill.Presentation.Safety.ProductionConfirmationRequest request) =>
        Owner is { } owner ? await Views.ProductionConfirmWindow.ShowAsync(owner, request) : new(false, false);

    /// <inheritdoc />
    public async ValueTask<Squill.Presentation.Safety.TransactionChoice> AskTransactionAsync(Squill.Presentation.Safety.TransactionCloseRequest request) =>
        Owner is { } owner ? await Views.TransactionAskWindow.ShowAsync(owner, request) : Squill.Presentation.Safety.TransactionChoice.Cancel;

    /// <inheritdoc />
    public async ValueTask<SaveChoice> AskSaveChangesAsync(string fileName)
    {
        if (Owner is not { } owner)
            return SaveChoice.Cancel;
        var window = new Window
        {
            Title = UiText.Get("file.saveChangesTitle"),
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var choice = SaveChoice.Cancel;
        Button Make(string key, SaveChoice result)
        {
            var button = new Button { Content = UiText.Get(key) };
            button.Click += (_, _) =>
            {
                choice = result;
                window.Close();
            };
            return button;
        }

        var save = Make("file.save", SaveChoice.Save);
        save.IsDefault = true;
        var cancel = Make("dialog.cancel", SaveChoice.Cancel);
        cancel.IsCancel = true;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { save, Make("file.dontSave", SaveChoice.DontSave), cancel } };
        window.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children = { new TextBlock { Text = UiText.Format("file.saveChanges", fileName), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap }, row },
        };
        await window.ShowDialog(owner);
        return choice;
    }

    /// <inheritdoc />
    public async ValueTask<Squill.Presentation.Query.ScriptErrorChoice> AskScriptErrorAsync(string statement, string message) =>
        Owner is { } owner ? await Views.ScriptErrorWindow.ShowAsync(owner, statement, message) : Squill.Presentation.Query.ScriptErrorChoice.Stop;

    /// <inheritdoc />
    public async ValueTask<string?> PromptAsync(string title, string message, string? initial)
    {
        var box = new TextBox { Text = initial };
        return await ShowAsync(title, message, box, (UiText.Get("dialog.ok"), true), (UiText.Get("dialog.cancel"), false)) is true ? box.Text ?? "" : null;
    }

    /// <inheritdoc />
    public async ValueTask<string?> PromptPasswordAsync(string profileName) =>
        Owner is { } owner ? await Views.PasswordPromptWindow.ShowAsync(owner, profileName) : null;

    /// <inheritdoc />
    public async ValueTask ShowRenameAsync(Squill.Presentation.Refactoring.RenameRefactoringViewModel rename)
    {
        if (Owner is { } owner)
            await Views.RenameWindow.ShowAsync(owner, rename);
    }

    /// <inheritdoc />
    public async ValueTask ShowDBeaverImportAsync(Squill.Presentation.Connections.DBeaverImportViewModel import)
    {
        if (Owner is { } owner)
            await Views.DBeaverImportWindow.ShowAsync(owner, import);
    }

    /// <inheritdoc />
    public async ValueTask<string?> PickSaveFileAsync(string suggestedName, string extension)
    {
        var storage = Owner?.StorageProvider;
        if (storage is null)
            return null;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            FileTypeChoices = [new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = [$"*.{extension}"] }],
        });
        return file?.TryGetLocalPath();
    }

    /// <inheritdoc />
    public async ValueTask<string?> PickOpenFileAsync(string title, IReadOnlyList<string> extensions)
    {
        var storage = Owner?.StorageProvider;
        if (storage is null)
            return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(title) { Patterns = [.. extensions.Select(e => $"*.{e}")] }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async ValueTask<string?> PickFolderAsync(string title)
    {
        var storage = Owner?.StorageProvider;
        if (storage is null)
            return null;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async ValueTask ShowImportWizardAsync(Squill.Presentation.Import.ImportWizardViewModel wizard)
    {
        if (Owner is { } owner)
            await Views.ImportWizardWindow.ShowAsync(owner, wizard);
    }

    /// <inheritdoc />
    public async ValueTask ShowTestDataAsync(Squill.Presentation.TestData.TestDataViewModel testData)
    {
        if (Owner is { } owner)
            await Views.TestDataWindow.ShowAsync(owner, testData);
    }

    /// <inheritdoc />
    public async ValueTask ShowDumpAsync(Squill.Presentation.Dump.DumpDialogViewModel dump)
    {
        if (Owner is { } owner)
            await Views.DumpWindow.ShowAsync(owner, dump);
    }

    /// <inheritdoc />
    public async ValueTask ShowRestoreAsync(Squill.Presentation.Restore.RestoreDialogViewModel restore)
    {
        if (Owner is { } owner)
            await Views.RestoreWindow.ShowAsync(owner, restore);
    }

    /// <inheritdoc />
    public async ValueTask ShowErrorAsync(string title, string message) =>
        await ShowAsync(title, message, null, (UiText.Get("dialog.ok"), true));

    private static Task<bool?> ShowAsync(string title, string message, Control? content, params (string Text, bool Result)[] buttons) =>
        ShowAsync(title, message, content, null, false, buttons);

    private static async Task<bool?> ShowAsync(string title, string? message, Control? content, Button? primary, bool primaryResult, params (string Text, bool Result)[] buttons)
    {
        var window = new Window
        {
            Title = title,
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var (text, result) in buttons)
        {
            var button = new Button { Content = text };
            button.Click += (_, _) => window.Close(result);
            row.Children.Add(button);
        }

        if (primary is not null)
        {
            primary.Click += (_, _) => window.Close(primaryResult);
            row.Children.Add(primary);
        }

        var body = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
        if (message is not null)
            body.Children.Add(new TextBlock { Text = message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap });
        if (content is not null)
            body.Children.Add(content);
        body.Children.Add(row);
        window.Content = body;

        return Owner is { } owner ? await window.ShowDialog<bool?>(owner) : null;
    }
}

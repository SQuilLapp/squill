using System.Globalization;
using System.Text;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Updates;

/// <summary>The "report an issue" link: the GitHub new-issue address with a body that holds only the app version, head, OS and language.</summary>
public sealed class IssueReport
{
    private const string NewIssueUrl = "https://github.com/squillapp/squill/issues/new";

    private IssueReport(string body, string url)
    {
        Body = body;
        Url = url;
    }

    /// <summary>Gets the text pre-filled in the issue body (no connection, path, SQL or log content).</summary>
    public string Body { get; }

    /// <summary>Gets the new-issue address with the body encoded in the query string and an empty title.</summary>
    public string Url { get; }

    /// <summary>Builds the report for the running application.</summary>
    /// <param name="version">The SemVer version of the running build.</param>
    /// <param name="head">The name of the UI head (WinUI or Avalonia).</param>
    /// <param name="os">The operating system name and version.</param>
    /// <param name="language">The UI language.</param>
    /// <returns>The report, ready to show and open.</returns>
    public static IssueReport Create(string version, string head, string os, UiLanguage language)
    {
        var body = new StringBuilder()
            .Append("- SQuilL: ").Append(version).Append('\n')
            .Append("- Head: ").Append(head).Append('\n')
            .Append("- OS: ").Append(os).Append('\n')
            .Append("- Language: ").Append(language.ToString()).Append("\n\n")
            .Append("**What happened?**\n\n")
            .ToString();
        return new IssueReport(body, string.Create(CultureInfo.InvariantCulture, $"{NewIssueUrl}?title=&body={Uri.EscapeDataString(body)}"));
    }

    /// <summary>Builds the text of the confirmation: what will be opened, the exact body, and the crash log hint.</summary>
    /// <param name="crashLogPath">Full path of the crash log to attach by hand, or <see langword="null"/> when this head has none.</param>
    /// <returns>The localized text.</returns>
    public string ConfirmText(string? crashLogPath)
    {
        var text = UiText.Format("reportIssue.confirm", Body);
        return crashLogPath is null ? text : text + "\n\n" + UiText.Format("reportIssue.crashLog", crashLogPath);
    }
}

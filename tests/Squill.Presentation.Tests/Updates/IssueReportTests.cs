using Squill.Presentation.Localization;
using Squill.Presentation.Updates;
using Xunit;

namespace Squill.Presentation.Tests.Updates;

public sealed class IssueReportTests
{
    [Fact]
    public void Create_EncodesOnlyVersionHeadOsAndLanguage()
    {
        var report = IssueReport.Create("1.2.0", "WinUI", "Microsoft Windows 10.0.26100", UiLanguage.English);

        Assert.StartsWith("https://github.com/squillapp/squill/issues/new?title=&body=", report.Url);
        Assert.Equal(report.Body, Uri.UnescapeDataString(report.Url[(report.Url.IndexOf("body=", StringComparison.Ordinal) + 5)..]));
        Assert.Contains("1.2.0", report.Body);
        Assert.Contains("WinUI", report.Body);
        Assert.Contains("Microsoft Windows 10.0.26100", report.Body);
        Assert.Contains("English", report.Body);
        Assert.DoesNotContain(' ', report.Url);
        Assert.DoesNotContain('\n', report.Url);
        Assert.DoesNotContain(Environment.UserName, report.Url, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConfirmText_ShowsBodyAndCrashLogOnlyWhenGiven()
    {
        using var scope = UiText.Override(UiLanguage.English);
        var report = IssueReport.Create("1.2.0", "Avalonia", "Linux", UiLanguage.English);

        Assert.Contains(report.Body, report.ConfirmText(null));
        Assert.DoesNotContain("crash.log", report.ConfirmText(null));
        Assert.Contains(@"C:\d\logs\crash.log", report.ConfirmText(@"C:\d\logs\crash.log"));
    }
}

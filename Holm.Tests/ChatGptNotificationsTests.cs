// Modified for Holm Local by mschr703 (2027).
namespace WinNotch.Tests;

public sealed class ChatGptNotificationsTests
{
    [Theory]
    [InlineData("ChatGPT", "Project", "ChatGPT finished a turn.", true, "Ready")]
    [InlineData("ChatGPT", "Project", "Your assistant has a question", true, "Question")]
    [InlineData("ChatGPT", "Project", "Your assistant needs your approval.", true, "Approval")]
    [InlineData("ChatGPT", "Project", "Here is the result. Shall we continue?", true, "Response")]
    [InlineData("ChatGPT", "Approval required", "Here is your result.", true, "Response")]
    [InlineData("ChatGPT", "Your assistant has a question", "ChatGPT finished a turn.", true, "Ready")]
    [InlineData("ChatGPT", "Project", "Here is the result.", false, "None")]
    [InlineData("ChatGPT", "ChatGPT", "A new version is available", true, "None")]
    [InlineData("Codex", "  EINGABE ERFORDERLICH ", "Project", false, "Question")]
    [InlineData("ChatGPT", "Antwort bereit", "", false, "Ready")]
    [InlineData("Codex", "Thread", "Freigabe erforderlich", false, "Approval")]
    [InlineData("Chrome", "ChatGPT", "Your assistant has a question", false, "None")]
    [InlineData("ChatGPT extension", "Codex", "Task completed", false, "None")]
    [InlineData("Discord", "ChatGPT finished a turn", "Approval required", false, "None")]
    [InlineData("", "ChatGPT", "Response ready", false, "None")]
    public void A_status_is_scoped_to_the_originating_app(string app, string title, string body, bool desktop, string expected)
        => Assert.Equal(expected, ChatGptNotifications.Classify(app, title, body, desktop).ToString());

#if HOLM_WINDOWS_TESTS
    [Theory]
    [InlineData("OpenAI.Codex_2p2nqsd0c76g0!App", true)]
    [InlineData("OpenAI.Codex_2p2nqsd0c76g0!App2", false)]
    [InlineData("Codex", false)]
    [InlineData(null, false)]
    public void Only_the_desktop_package_can_identify_a_preview(string? id, bool expected)
        => Assert.Equal(expected, Holm.Platform.Windows.WindowsNotificationsPlatform.IsChatGptDesktop(id));
#endif
}

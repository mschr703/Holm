// Modified for Holm Local by mschr703 (2027).
using System;

namespace WinNotch;

internal enum ChatGptStatus { None, Ready, Response, Question, Approval }

internal static class ChatGptNotifications
{
    // A browser title or another app mentioning ChatGPT is never a source.
    // Some clients use the status as a title, others put it below the chat name.
    internal static ChatGptStatus Classify(string app, string title, string body, bool desktop)
    {
        if (!desktop && !IsApp(app)) return ChatGptStatus.None;
        var status = Status(body);
        if (status != ChatGptStatus.None) return status;
        // With a body the Windows title is normally a user-selected chat name.
        // Even a chat named "Approval required" must not request approval.
        if (!desktop || string.IsNullOrWhiteSpace(body)) return Status(title);

        // The Windows desktop app also sends a thread title and the answer
        // itself. Only the exact package can use this fallback. A preview is
        // evidence of a response, not an explicit success or input request.
        return !string.IsNullOrWhiteSpace(title) && !IsApp(title) && !string.IsNullOrWhiteSpace(body)
            ? ChatGptStatus.Response : ChatGptStatus.None;
    }

    internal static bool IsApp(string name) => name.Trim().ToLowerInvariant() is "chatgpt" or "codex" or "openai.chatgpt" or "com.openai.chatgpt";

    static ChatGptStatus Status(string text) => text.Trim().TrimEnd('.', '!', '…').ToLowerInvariant() switch
    {
        "your assistant has a question" or "chatgpt has a question" or "codex has a question" or
        "your assistant needs your input" or "chatgpt needs your input" or "codex needs your input" or
        "input required" or "your input is required" or "response required" or "question for you" or
        "dein assistent hat eine frage" or "deine assistentin hat eine frage" or
        "chatgpt hat eine frage" or "codex hat eine frage" or "eingabe erforderlich" or
        "deine eingabe ist erforderlich" or "antwort erforderlich" or "frage an dich" => ChatGptStatus.Question,

        "your assistant needs your approval" or "your assistant needs your permission" or
        "your assistant is requesting approval" or "your assistant is requesting permission" or
        "chatgpt needs your approval" or "codex needs your approval" or "approval requested" or
        "approval required" or "permission requested" or "freigabe erforderlich" or
        "genehmigung erforderlich" or "genehmigung angefordert" or "zustimmung erforderlich" => ChatGptStatus.Approval,

        "chatgpt finished a turn" or "codex finished a turn" or "turn complete" or "task complete" or
        "task completed" or "your response is ready" or "response ready" or "response complete" or
        "deine antwort ist fertig" or "antwort bereit" or "antwort abgeschlossen" or
        "aufgabe abgeschlossen" or "chatgpt hat geantwortet" or "codex hat geantwortet" => ChatGptStatus.Ready,

        _ => ChatGptStatus.None,
    };
}

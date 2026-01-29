using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Core;
using CtQuizGate.Domain;

namespace CtQuizGate.Ui;

public sealed class QuizMenuUi
{
    private readonly Action<CCSPlayerController, int> _onAnswer;

    public QuizMenuUi(Action<CCSPlayerController, int> onAnswer) => _onAnswer = onAnswer;

    public void ShowQuestion(CCSPlayerController player, string title, Question q)
    {
        var menu = new ChatMenu(title);
        menu.AddMenuOption($"❓ {q.Text}", (_, _) => { });

        for (int i = 0; i < q.Answers.Count; i++)
        {
            var idx = i;
            menu.AddMenuOption($"{i + 1}) {q.Answers[i]}", (p, _) => _onAnswer(p, idx));
        }

        MenuManager.OpenChatMenu(player, menu);
    }
}

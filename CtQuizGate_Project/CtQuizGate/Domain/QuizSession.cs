namespace CtQuizGate.Domain;

public sealed class QuizSession
{
    public List<Question> Questions { get; }
    public int Index { get; set; }

    public QuizSession(List<Question> questions)
    {
        Questions = questions;
        Index = 0;
    }
}

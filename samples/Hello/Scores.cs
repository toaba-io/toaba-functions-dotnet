using Toaba.Functions;

namespace Hello;

public record ScoreResult(int Level, int Score, int Stars);

public static class Scores
{
    [Function("levels/{level}/score")]
    public static ScoreResult SubmitScore(int level, int score)
    {
        if (score is < 0 or > 100_000)
            throw new FunctionException("score_out_of_range", "Scores run from 0 to 100,000", 422);

        int stars = score >= 9_000 ? 3 : score >= 5_000 ? 2 : 1;
        return new ScoreResult(level, score, stars);
    }
}

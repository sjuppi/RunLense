namespace RunLens;

public readonly record struct RunOutcome(long StartTime, bool Win);
public readonly record struct WinEstimate(double Probability, int Runs, int Wins);

public static class WinFilter
{
    public static WinEstimate? Estimate(IEnumerable<RunOutcome> outcomes)
    {
        var groups = outcomes.OrderBy(o => o.StartTime).GroupBy(o => o.StartTime);
        double mean = 0.5;
        double variance = 0.0625;
        int total = 0, wins = 0;
        foreach (var group in groups)
        {
            int n = 0, w = 0;
            foreach (var outcome in group) { n++; if (outcome.Win) w++; }
            double predictedVariance = variance + 0.01;
            double gain = predictedVariance / (predictedVariance + 0.25 / n);
            mean += gain * ((double)w / n - mean);
            variance = (1 - gain) * predictedVariance;
            total += n;
            wins += w;
        }
        return total == 0 ? null : new WinEstimate(Math.Clamp(mean, 0, 1), total, wins);
    }
}

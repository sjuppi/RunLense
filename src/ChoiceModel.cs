namespace RunLens;

public sealed class ChoiceCount
{
    public int Offered, Picked, PickWins, Passed, PassWins;
}

public sealed class ChoiceModel
{
    public readonly Dictionary<string, Dictionary<int, ChoiceCount>> Counts = new();
    public readonly Dictionary<string, double> Scores = new();
    public int Events;
    private const double Ridge = 1.0;

    public static ChoiceModel Fit(IReadOnlyList<CompletedChoice> observations)
    {
        var model = new ChoiceModel { Events = observations.Count };
        var ids = observations.SelectMany(o => Options(o.Event))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return model;
        var indices = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i, StringComparer.Ordinal);
        var events = observations.Select(o => (o, options: Options(o.Event).Select(id => indices[id]).ToArray(),
            chosen: indices[o.Event.Choice])).ToArray();
        foreach (var (o, _, _) in events)
        {
            foreach (string id in Options(o.Event))
            {
                if (!model.Counts.TryGetValue(id, out var acts)) model.Counts[id] = acts = new();
                if (!acts.TryGetValue(o.Event.Act, out var count)) acts[o.Event.Act] = count = new();
                count.Offered++;
                if (id == o.Event.Choice) { count.Picked++; if (o.Win) count.PickWins++; }
                else { count.Passed++; if (o.Win) count.PassWins++; }
            }
        }
        var x = new double[ids.Length];
        var gradient = new double[ids.Length];
        double objective = Objective(x, gradient, events);
        for (int iteration = 0; iteration < 1000; iteration++)
        {
            double norm = Math.Sqrt(gradient.Sum(g => g * g));
            if (norm < 1e-7) break;
            double step = 1.0;
            var candidate = new double[x.Length];
            var nextGradient = new double[x.Length];
            double next;
            do
            {
                for (int j = 0; j < x.Length; j++) candidate[j] = x[j] - step * gradient[j];
                next = Objective(candidate, nextGradient, events);
                if (next <= objective - 1e-4 * step * norm * norm) break;
                step *= 0.5;
            } while (step > 1e-12);
            if (step <= 1e-12) break;
            x = candidate;
            gradient = nextGradient;
            objective = next;
        }
        for (int i = 0; i < ids.Length; i++)
            model.Scores[ids[i]] = 1000 + 400 * x[i] / Math.Log(10);
        return model;
    }

    private static IEnumerable<string> Options(ChoiceEvent item) =>
        item.SkipAvailable ? item.Cards.Append(ChoiceData.Skip) : item.Cards;

    private static double Objective(double[] x, double[] gradient, (CompletedChoice o, int[] options, int chosen)[] events)
    {
        double value = 0;
        for (int i = 0; i < x.Length; i++) { value += Ridge * x[i] * x[i] / 2; gradient[i] = Ridge * x[i]; }
        foreach (var (_, options, chosen) in events)
        {
            double max = options.Max(i => x[i]);
            double sum = options.Sum(i => Math.Exp(x[i] - max));
            value += max + Math.Log(sum) - x[chosen];
            foreach (int i in options) gradient[i] += Math.Exp(x[i] - max) / sum;
            gradient[chosen]--;
        }
        return value;
    }
}

namespace RunLens;

public sealed class ChoiceAttempt
{
    private ChoiceEvent? candidate;
    private bool multiple;

    public void Select(ChoiceEvent? choice)
    {
        if (candidate != null) { multiple = true; return; }
        candidate = choice;
    }

    public void Reroll()
    {
        if (candidate != null) multiple = true;
        candidate = null;
    }

    public ChoiceEvent? CompletedPick(bool complete) =>
        complete && !multiple && candidate is { Choice: not ChoiceData.Skip } ? candidate : null;

    public ChoiceEvent? FinalSkip() =>
        !multiple && candidate is { Choice: ChoiceData.Skip } ? candidate : null;
}

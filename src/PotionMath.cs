namespace RunLens;

public static class PotionMath
{
    public static double StandardChance(float current, bool elite, bool forced) =>
        forced ? 1 : Math.Clamp(current + (elite ? 0.125 : 0), 0, 1);
}

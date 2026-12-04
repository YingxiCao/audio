public abstract class SnowConsoleProfile
{
    public float[] Values { get; }
    public bool Edited { get; private set; }

    protected SnowConsoleProfile(float density, float moisture, float compaction, float crystalSize, float temperature)
    {
        Values = new[] { density, moisture, compaction, crystalSize, temperature };
    }

    public void Adjust(int index, float value)
    {
        Values[index] = value;
        Edited = true;
    }
}

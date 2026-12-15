public readonly record struct TimberLength(int Quarters)
{
    public int Numerator => Quarters;
    public int Denominator => 4;
    public string Unit => "m";
}

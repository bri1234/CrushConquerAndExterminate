namespace GameAi.AiBotNeon.Placement;

/// <summary>Named input positions; zero through three encode the spatial decision kind.</summary>
public static class PlacementFeatures
{
    public const int Wait = 4;
    public const int Travel = 5;
    public const int Congestion = 6;
    public const int Exposure = 7;
    public const int Space = 8;
    public const int TankerRoute = 9;
    public const int NeedsClearance = 10;
    public const int Reserved = 11;
    public const int LocalThreatPower = 12;
    public const int FrontDistance = 13;
    public const int RouteExposure = 14;
    public const int RouteDetour = 15;
    public const int Count = 16;
}

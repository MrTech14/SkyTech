namespace SkyTech.Core;

public sealed record Frame(byte[] Jpeg, int Width, int Height, ulong Hash);

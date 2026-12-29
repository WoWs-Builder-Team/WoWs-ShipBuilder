namespace WoWsShipBuilder.Web.Infrastructure.Data;

/// <summary>
/// Thrown when the game data could not be loaded completely. The server must not start with incomplete data.
/// </summary>
public sealed class GameDataLoadException : Exception
{
    public GameDataLoadException()
    {
    }

    public GameDataLoadException(string message)
        : base(message)
    {
    }

    public GameDataLoadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

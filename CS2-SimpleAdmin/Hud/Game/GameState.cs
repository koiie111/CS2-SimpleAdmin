namespace CS2_SimpleAdmin;

public partial class CS2_SimpleAdmin
{
    internal static IReadOnlyList<Models.DisconnectedPlayer> HudDisconnected =>
        DisconnectedPlayers.ToArray();
}

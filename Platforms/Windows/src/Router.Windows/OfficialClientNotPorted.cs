using Router.Core.Official;

namespace Router.Windows;

/// <summary>
/// The Windows Check Point client is not supported yet: how to check and close it
/// is decided in stage 0 on a real PC. Until then every handover is refused, so the
/// engine stops with <c>OFFICIAL_GUI_HANDOFF_FAILED</c> and the official VPN stays as it is.
/// </summary>
public sealed class OfficialClientNotPorted : IOfficialClient
{
    public bool IsCompatible(bool checkPort) => false;

    public Task<bool> CloseIfIdleAsync(bool checkPort, CancellationToken cancellationToken) => Task.FromResult(false);
}

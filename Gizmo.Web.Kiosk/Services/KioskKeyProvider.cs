using Gizmo.Web.Api.Kiosk.Clients;

namespace Gizmo.Web.Kiosk.Services
{
    /// <summary>
    /// Keeps the kiosk key for the kiosk key header.
    /// </summary>
    /// <remarks>
    /// The key is kept in memory only, never in browser storage.
    /// </remarks>
    public sealed class KioskKeyProvider : IKioskKeyProvider
    {
        /// <inheritdoc/>
        public string? Key { get; set; }
    }
}

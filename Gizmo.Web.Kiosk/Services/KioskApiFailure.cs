using System.Net;
using Gizmo.Web.Api.Clients;

namespace Gizmo.Web.Kiosk.Services
{
    /// <summary>
    /// Kiosk api failure kind.
    /// </summary>
    public enum KioskFailureKind
    {
        /// <summary>
        /// Server not reachable or failed, the call is retried.
        /// </summary>
        Connection = 0,

        /// <summary>
        /// Too many attempts, the call is retried later.
        /// </summary>
        RateLimited = 1,

        /// <summary>
        /// The kiosk key was rejected.
        /// </summary>
        KeyRejected = 2,

        /// <summary>
        /// A setting from the url points to something that does not exist.
        /// </summary>
        NotConfigured = 3,
    }

    /// <summary>
    /// Classifies kiosk api failures.
    /// </summary>
    public static class KioskApiFailure
    {
        /// <summary>
        /// Gets the failure kind of an exception thrown by a kiosk api call.
        /// </summary>
        public static KioskFailureKind Classify(Exception exception) => exception switch
        {
            WebApiClientException { HttpStatusCode: HttpStatusCode.Unauthorized } => KioskFailureKind.KeyRejected,
            WebApiClientException { HttpStatusCode: HttpStatusCode.NotFound } => KioskFailureKind.NotConfigured,
            WebApiClientException { HttpStatusCode: HttpStatusCode.TooManyRequests } => KioskFailureKind.RateLimited,
            KioskConfigurationException => KioskFailureKind.NotConfigured,
            _ => KioskFailureKind.Connection,
        };
    }
}

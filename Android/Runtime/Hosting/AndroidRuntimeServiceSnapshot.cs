using PasswordManagerLocal.Common.Core.Models.Runtime;
using PasswordManagerLocal.Common.Core.Models.BackgroundSync;
using PasswordManagerLocal.Android.Runtime.ForegroundService;

namespace PasswordManagerLocal.Android.Runtime.Hosting;

public sealed record AndroidRuntimeServiceSnapshot(
    bool HasRuntimeComposition,
    bool HasInteractiveAttachment,
    bool HasBackgroundLease,
    bool IsForeground,
    bool IsDisposed,
    bool IsRuntimeUnsafe,
    bool AcceptsInteractiveAttachments,
    BackendLifetimeReason ActiveReasons,
    AndroidServiceStartPhase ServiceStartPhase,
    bool IsRuntimeReady,
    bool RequiresUserAction,
    AndroidNotificationAvailability NotificationAvailability);

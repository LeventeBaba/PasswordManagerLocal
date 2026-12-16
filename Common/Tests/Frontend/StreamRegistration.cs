using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed record StreamRegistration(Guid? UserId)
{
    public Channel<FrontendChangeStreamEvent> Events { get; } = Channel.CreateBounded<FrontendChangeStreamEvent>(64);
    public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource CleanupEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource? CleanupRelease { get; set; }
}

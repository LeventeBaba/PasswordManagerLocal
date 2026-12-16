using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using ReactiveUI;
using ReactiveUI.Primitives;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

internal sealed class CommandCompletionObserver(TaskCompletionSource completed) : IObserver<RxVoid>
{
    public void OnNext(RxVoid value) { }


    public void OnError(Exception error) => completed.TrySetException(error);


    public void OnCompleted() => completed.TrySetResult();
}

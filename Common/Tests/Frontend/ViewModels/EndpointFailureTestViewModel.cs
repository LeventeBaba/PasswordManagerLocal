using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using System.Reflection;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

internal sealed class EndpointFailureTestViewModel(UiPreferencesService preferences) : ViewModelBase(preferences)
{
    public string SafeMessage(Exception exception) => GetSafeErrorMessage(exception);
}

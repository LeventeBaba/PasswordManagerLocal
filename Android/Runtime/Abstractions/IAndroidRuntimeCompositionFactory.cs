using PasswordManagerLocal.Common.Backend.Hosting;

namespace PasswordManagerLocal.Android.Runtime.Abstractions;

public interface IAndroidRuntimeCompositionFactory
{
    BackendRuntimeComposition Create();
}

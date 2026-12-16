using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PasswordManagerLocal.Common.Tests.Frontend.Presentation;

internal sealed class RecordingTemplate : IDataTemplate
{
    public int BuildCount { get; private set; }
    public object? LastData { get; private set; }
    public bool Match(object? data) => true;


    public Control? Build(object? data)
    {
        BuildCount++;
        LastData = data;
        return null;
    }
}

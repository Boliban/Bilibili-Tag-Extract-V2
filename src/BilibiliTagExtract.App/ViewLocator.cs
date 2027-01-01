using Avalonia.Controls;
using Avalonia.Controls.Templates;
using BilibiliTagExtract.App.ViewModels;

namespace BilibiliTagExtract.App;

/// <summary>
/// Maps page view models to their views by naming convention.
/// Reflection-based lookup is acceptable for the desktop skeleton; revisit it when trimming is enabled.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    public Control? Build(object? param)
    {
        if (param is null)
        {
            return null;
        }

        string typeName = param.GetType().FullName!.Replace("ViewModel", "View", StringComparison.Ordinal);
        Type? viewType = Type.GetType(typeName);
        if (viewType is not null)
        {
            return (Control)Activator.CreateInstance(viewType)!;
        }

        return new TextBlock { Text = $"未找到视图：{typeName}" };
    }

    public bool Match(object? data)
    {
        return data is ViewModelBase;
    }
}

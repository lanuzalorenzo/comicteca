using Comicteca.App.Core;
using Microsoft.Maui.ApplicationModel;

namespace Comicteca.App.Servicios;

public sealed class VersionApp : IVersionApp
{
    public string Version => $"{AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})";
}

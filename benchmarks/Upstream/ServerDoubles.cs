// SPDX-License-Identifier: GPL-3.0-only
// Only the properties touched by upstream ResultStore, with a real directory and files.
namespace MediaBrowser.Controller.Entities
{
    public record BaseItem(Guid Id, string Path);
}

namespace MediaBrowser.Common.Configuration
{
    public interface IApplicationPaths
    {
        string DataPath { get; }
    }

    public record Paths(string DataPath) : IApplicationPaths;
}

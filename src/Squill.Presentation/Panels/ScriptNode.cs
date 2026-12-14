using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Squill.Presentation.Panels;

/// <summary>A script folder or <c>.sql</c> file shown in the Files panel.</summary>
public sealed partial class ScriptNode : ObservableObject
{
    /// <summary>Initializes a node.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="isFolder">Whether the node is a folder.</param>
    /// <param name="parent">The folder that lists the node; <see langword="null"/> for a root and a favorite.</param>
    public ScriptNode(string path, bool isFolder, ScriptNode? parent)
    {
        Path = path;
        IsFolder = isFolder;
        Parent = parent;
        Name = System.IO.Path.GetFileName(path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
    }

    /// <summary>Gets the full path.</summary>
    public string Path { get; }

    /// <summary>Gets the file or folder name.</summary>
    public string Name { get; }

    /// <summary>Gets whether the node is a folder.</summary>
    public bool IsFolder { get; }

    /// <summary>Gets the folder node that lists this node, if any.</summary>
    public ScriptNode? Parent { get; }

    /// <summary>Gets the sub-folders and files; empty until <see cref="FilesPanelViewModel.Expand"/> loaded them.</summary>
    public ObservableCollection<ScriptNode> Children { get; } = [];

    /// <summary>Gets whether <see cref="Children"/> were read from disk.</summary>
    public bool IsLoaded { get; internal set; }

    /// <summary>Gets or sets whether the folder is expanded.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>Gets or sets whether the node is pinned in the favorites.</summary>
    [ObservableProperty]
    public partial bool IsFavorite { get; internal set; }

    /// <summary>Gets or sets the Git status letter (<c>M</c>, <c>A</c>, <c>D</c>, <c>?</c>) of a file; <see langword="null"/> when clean or outside a working tree.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GitMark))]
    public partial char? GitLetter { get; internal set; }

    /// <summary>Gets <see cref="GitLetter"/> as a plain <see cref="char"/> (<c>'\0'</c> when none), because WinUI <c>x:Bind</c> skips the update when a nullable source becomes <see langword="null"/>.</summary>
    public char GitMark => GitLetter ?? '\0';

    /// <summary>Gets or sets a notice shown under the folder, such as the entry cap.</summary>
    [ObservableProperty]
    public partial string? Notice { get; internal set; }
}

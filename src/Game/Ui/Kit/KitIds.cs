using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// Stable ids of the Kit components (iteration 2, В2, 04_ui_design.md §D3): every component takes an id and keeps it as its
/// node name, so smoke tests and the click metric find a control by its id, not by its place in the tree.
/// </summary>
public static class KitIds
{
    /// <summary>The component with <paramref name="id"/> anywhere under <paramref name="root"/>, or null.</summary>
    public static T? Find<T>(Node root, string id)
        where T : Node
    {
        ArgumentNullException.ThrowIfNull(root);
        return root.FindChild(id, recursive: true, owned: false) as T;
    }

    /// <summary>Gives <paramref name="node"/> its id (a node name: no dots, slashes or colons).</summary>
    public static void Set(Node node, string id)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentException.ThrowIfNullOrEmpty(id);
        if (id.AsSpan().IndexOfAny("./:@%\"") >= 0)
        {
            throw new ArgumentException($"'{id}' cannot be a node name.", nameof(id));
        }

        node.Name = id;
    }
}

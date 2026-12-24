using Godot;

namespace Isekai.Presentation.Town;

/// <summary>
/// Le hall de la guilde (notes de conception §10.5) : une taverne comme les autres
/// (<see cref="TavernView"/>), avec en plus le tableau de quêtes et celui des groupes.
/// </summary>
public partial class GuildHallView : TavernView
{
    public QuestBoardView Board { get; private set; } = null!;

    public GroupBoardView Groups { get; private set; } = null!;

    public override Vector3? BoardAt => Board.GlobalPosition;

    public override void _Ready()
    {
        Board = GetNode<QuestBoardView>("QuestBoard");
        Groups = GetNode<GroupBoardView>("GroupBoard");
        base._Ready();
    }

    /// <summary>Le héros sort.</summary>
    public override void Leave(Camera3D camera)
    {
        Board.Close();
        base.Leave(camera);
    }
}

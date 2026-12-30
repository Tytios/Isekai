using System.Linq;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// L'arbre de compétences dans la partie (§6.2) : un point par niveau, dépensé quand on veut. Les effets de combat
/// partent avec la fiche du héros (<see cref="Perks"/>) ; les autres se lisent ici, là où ils servent.
/// </summary>
public partial class WorldController
{
    private SkillMenu _skillMenu = null!;
    private SkillTree _skillTree = null!;

    private int SkillPoints => _skillTree.Left(_progress.Level, _progress.Skills);

    /// <summary>Ce qui le change en combat : ses compétences, ses pouvoirs, ses pièces rares, ses ensembles et son bouclier.</summary>
    private Perks HeroPerks
    {
        get
        {
            Perks learned = _skillTree.PerksOf(_progress.Skills);
            return _outfit.PerksWith(learned with { Powers = _progress.Powers, Block = learned.Block + Held.Sum(w => w.Block) });
        }
    }

    private int Skilled(SkillEffect effect) => _skillTree.Total(effect, _progress.Skills);

    private void SetUpSkills()
    {
        _skillTree = Catalog.Skills!.ToTree();
        _skillMenu = new SkillMenu { Name = "SkillMenu" };
        AddChild(_skillMenu);
        _skillMenu.Changed += () =>
        {
            _heroHp = System.Math.Clamp(_heroHp, 1, MaxHeroHp);
            ApplyTraining();
            ApplyAmbidexterity();
        };
        _skillMenu.Closed += () =>
        {
            NoticeDeeds();
            RefreshExplorationHud();
            SaveNow();
        };
    }

    private void OpenSkills()
    {
        StopWalking();
        _skillMenu.Open(Catalog.Skills!, _skillTree, _progress, () => InHamlet || InCampZone(_heroCell) || InVillage(_heroCell));
    }

    /// <summary>Le butin, pour qui sait chercher.</summary>
    private LootDrop WithNose(LootDrop drop)
        => Skilled(SkillEffect.Luck) is var luck and > 0 ? drop with { Chance = System.Math.Min(1f, drop.Chance * (1f + (luck / 100f))) } : drop;
}

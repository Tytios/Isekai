using Godot;
using Isekai.Core;
using Isekai.Simulation.Feel;

namespace Isekai.Presentation.World;

/// <summary>Sons du monde : musique selon le lieu, l'heure et le danger ; pas du héros selon le sol.</summary>
public partial class WorldController
{
    private MusicMood _fightMusic = MusicMood.Combat;

    private void TickMusic()
    {
        AudioService audio = Game.Instance.Audio;
        // Dans une salle, la musique vient du barde (HallBard) : pas de musique « de nulle part ».
        audio.PlayMusic(_combat is not null ? _fightMusic : Indoors || NearTheBand ? MusicMood.None : MusicPicker.Travelling(WorldHour, InHamlet));
        if (_combat is null)
        {
            // Devant le tableau, on est toujours dans la salle : la musique ne s'étouffe pas.
            audio.Muffled = MenuOpen && Hall?.Board.IsOpen != true;
        }
    }

    /// <summary>Bruit de pas, et un peu de poussière au sprint.</summary>
    private void OnHeroFootfall(bool sprinting)
    {
        bool hard = InDen || (_combat is null && (InHamlet || OnRoad));
        Game.Instance.Audio.Play(Indoors ? Sfx.StepWood : hard ? Sfx.StepStone : Sfx.StepGrass, sprinting ? 5f : _crouching ? -11f : 0f, sprinting ? 0.92f : 1f);
        if (sprinting && !Indoors)
        {
            _heroView.Puff();
        }
    }

    private bool OnRoad => Grid.Terrain is { } terrain && terrain.Relief.Sample(new System.Numerics.Vector2(_heroView.GlobalPosition.X, _heroView.GlobalPosition.Z)).Road > 0.5f;
}

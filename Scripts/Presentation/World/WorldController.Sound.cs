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
        audio.PlayMusic(_combat is not null ? _fightMusic : MusicPicker.Travelling(WorldHour, InHamlet));
        if (_combat is null)
        {
            audio.Muffled = MenuOpen;
        }
    }

    /// <summary>Bruit de pas, et un peu de poussière au sprint.</summary>
    private void OnHeroFootfall(bool sprinting)
    {
        bool hard = _combat is null && (InHamlet || OnRoad);
        Game.Instance.Audio.Play(hard ? Sfx.StepStone : Sfx.StepGrass, sprinting ? 5f : 0f, sprinting ? 0.92f : 1f);
        if (sprinting)
        {
            _heroView.Puff();
        }
    }

    private bool OnRoad => Grid.Terrain is { } terrain && terrain.Relief.Sample(new System.Numerics.Vector2(_heroView.GlobalPosition.X, _heroView.GlobalPosition.Z)).Road > 0.5f;
}

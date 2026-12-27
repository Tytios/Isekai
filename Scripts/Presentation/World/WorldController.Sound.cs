using Godot;
using Isekai.Core;
using Isekai.Simulation.Feel;
using Isekai.Simulation.Living;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>Sons du monde : musique selon le lieu, l'heure et le danger ; pas du héros selon le sol.</summary>
public partial class WorldController
{
    private MusicMood _fightMusic = MusicMood.Combat;

    private void TickMusic()
    {
        AudioService audio = Game.Instance.Audio;
        // Dans une salle, la musique vient du barde (HallBard) : pas de musique « de nulle part ».
        audio.PlayMusic(_combat is not null ? _fightMusic : Indoors || NearTheBand || IsHushed ? MusicMood.None : MusicPicker.Travelling(WorldHour, MusicHere, Sky.Season == Season.Winter && WeatherClock.SnowOnGround(Seed, PlaySeconds) > 0.3f || Weather.Kind == WeatherKind.Snow));
        if (_combat is null)
        {
            // Devant le tableau, on est toujours dans la salle : la musique ne s'étouffe pas.
            audio.Muffled = MenuOpen && Hall?.Board.IsOpen != true;
        }
    }

    private MusicPlace MusicHere
        => _dungeon is { } below ? below.Data.Style is DenStyle.Cistern or DenStyle.Quarry ? MusicPlace.Deep : MusicPlace.Dungeon
            : InDen ? MusicPlace.Dungeon
            : !InHamlet ? MusicPlace.Wild
            : Village?.Look == "capital" ? MusicPlace.Capital : MusicPlace.Village;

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

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Controls;

namespace Isekai.Core;

/// <summary>
/// Noms des actions d'entrée du jeu, leurs touches (modifiables dans les options) et leur nom à l'écran.
/// </summary>
/// <remarks>
/// Les touches utilisent la position PHYSIQUE (<see cref="InputEventKey.PhysicalKeycode"/>) : sur un
/// clavier AZERTY, « avancer » est donc la touche Z, et sur QWERTY la touche W, sans rien
/// configurer. La disposition ne change que les lettres écrites à l'écran ; elle est détectée, et le
/// joueur peut l'imposer.
/// </remarks>
public static class InputActions
{
    public const string MoveForward = "move_forward";
    public const string MoveBack = "move_back";
    public const string MoveLeft = "move_left";
    public const string MoveRight = "move_right";
    public const string CameraForward = "camera_forward";
    public const string CameraBack = "camera_back";
    public const string CameraLeft = "camera_left";
    public const string CameraRight = "camera_right";
    public const string CameraRotateLeft = "camera_rotate_left";
    public const string CameraRotateRight = "camera_rotate_right";
    public const string Cancel = "cancel";
    public const string EndTurn = "end_turn";
    public const string Bag = "bag";
    public const string CombatSpeed = "combat_speed";
    public const string Deck = "deck";
    public const string Trades = "trades";
    public const string Journal = "journal";
    public const string Career = "career";
    public const string Bestiary = "bestiary";
    public const string WorldMap = "world_map";
    public const string Meditate = "meditate";
    public const string HeroPanel = "hero_panel";
    public const string React = "react";
    public const string Dodge = "dodge";
    public const string Interact = "interact";
    public const string Sprint = "sprint";
    public const string Crouch = "crouch";
    public const string Mount = "mount";
    public const string SwapWeapon = "swap_weapon";
    public const string Skills = "skills";
    public const string SortBag = "bag_sort";
    public const string StackPiles = "bag_stack";
    public const string SplitPile = "bag_split";

    /// <summary>Commandes que le joueur peut changer : action, nom affiché, touche d'origine.</summary>
    public static readonly IReadOnlyList<(string Action, string Label, Key Default)> Rebindable = new[]
    {
        (MoveForward, "AVANCER", Key.W),
        (MoveBack, "RECULER", Key.S),
        (MoveLeft, "ALLER À GAUCHE", Key.A),
        (MoveRight, "ALLER À DROITE", Key.D),
        (CameraRotateLeft, "TOURNER LA VUE À GAUCHE", Key.Q),
        (CameraRotateRight, "TOURNER LA VUE À DROITE", Key.E),
        (Sprint, "SPRINTER", Key.Shift),
        (Crouch, "S'ACCROUPIR, SE RELEVER", Key.Ctrl),
        (Interact, "INTERAGIR", Key.E),
        (Mount, "MONTER À CHEVAL, DESCENDRE", Key.H),
        (Bag, "SAC", Key.I),
        (Deck, "DECK", Key.C),
        (Trades, "MÉTIERS", Key.K),
        (Journal, "CARNET DE QUÊTES", Key.J),
        (WorldMap, "CARTE DU MONDE", Key.M),
        (Career, "CARTE D'AVENTURIER", Key.G),
        (Bestiary, "COLLECTION", Key.B),
        (Skills, "ARBRE DE COMPÉTENCES", Key.T),
        (Meditate, "MÉDITER", Key.N),
        (HeroPanel, "CADRE DU HÉROS : DÉTAIL", Key.P),
        (SwapWeapon, "CHANGER D'ARME", Key.R),
        (EndTurn, "VALIDER LE TOUR", Key.Space),
        (React, "PARER", Key.Space),
        (Dodge, "ESQUIVER", Key.Shift),
        (CombatSpeed, "COMBAT RAPIDE", Key.V),
        (SortBag, "SAC : RANGER PAR TYPE", Key.R),
        (StackPiles, "SAC : RÉUNIR LES PILES", Key.T),
        (SplitPile, "SAC : SÉPARER UNE PILE", Key.X),
    };

    // Seconde touche d'une commande, tant qu'elle ne sert pas à autre chose. La carte s'ouvre avec la
    // touche marquée M partout : sur un clavier AZERTY, elle est à la place du point-virgule QWERTY.
    private static readonly Dictionary<string, Key> Alternates = new() { [Bag] = Key.Tab, [React] = Key.F, [Interact] = Key.Enter, [WorldMap] = Key.Semicolon };

    // Touches fixes : menus, curseur et numéros de cartes en combat.
    private static readonly Dictionary<string, Key> Fixed = new()
    {
        [CameraForward] = Key.Up,
        [CameraBack] = Key.Down,
        [CameraLeft] = Key.Left,
        [CameraRight] = Key.Right,
        [Cancel] = Key.Escape,
    };

    private static readonly Key[] Reserved = Fixed.Values.Concat(new[] { Key.Enter, Key.KpEnter, Key.Backspace, Key.Tab })
        .Concat(Enumerable.Range(0, 10).Select(i => Key.Key0 + i)).ToArray();

    /// <summary>Touches actuelles.</summary>
    public static KeyBindings Bindings { get; } = new(Rebindable.ToDictionary(r => r.Action, r => (long)r.Default), Reserved.Select(k => (long)k));

    /// <summary>Disposition choisie (automatique par défaut).</summary>
    public static KeyboardLayout Layout { get; set; } = KeyboardLayout.Auto;

    /// <summary>Touches ou disposition changées : les aides à l'écran se réécrivent.</summary>
    public static event Action? Changed;

    /// <summary>Inscrit toutes les actions et leurs touches auprès de Godot (à refaire après un changement).</summary>
    public static void Apply()
    {
        foreach ((string action, Key key) in Fixed)
        {
            SetKeys(action, key);
        }

        var used = Rebindable.Select(r => (Key)Bindings[r.Action]).ToHashSet();
        foreach ((string action, _, _) in Rebindable)
        {
            var key = (Key)Bindings[action];
            if (Alternates.TryGetValue(action, out Key other) && !used.Contains(other))
            {
                SetKeys(action, key, other);
            }
            else
            {
                SetKeys(action, key);
            }
        }

        Changed?.Invoke();
    }

    /// <summary>Disposition réellement branchée, d'après la lettre que produit la touche en haut à gauche.</summary>
    public static KeyboardLayout DetectLayout()
        => DisplayServer.GetName() == "headless" ? KeyboardLayout.Qwerty : KeyBindings.Detect((char)DisplayServer.KeyboardGetKeycodeFromPhysical(Key.Q));

    /// <summary>Le joueur est passé du clavier à la manette, ou l'inverse : les aides se réécrivent.</summary>
    public static void Refresh() => Changed?.Invoke();

    /// <summary>Joue-t-on à la manette en ce moment ?</summary>
    public static bool OnPad => Game.Instance.Pad?.Active == true;

    /// <summary>Touche « interagir » que la manette enfonce : Entrée, sauf si le joueur l'a donnée à autre chose.</summary>
    public static Key InteractKey => Rebindable.All(r => (Key)Bindings[r.Action] != Key.Enter) ? Key.Enter : (Key)Bindings[Interact];

    /// <summary>Le bouton de la manette si on joue avec, sinon le nom de la touche.</summary>
    public static string KeyOf(string action) => (OnPad ? Game.Instance.Pad.NameOf(action) : null) ?? KeyboardKeyOf(action);

    /// <summary>Nom de la touche d'une commande, tel qu'imprimé sur le clavier du joueur.</summary>
    public static string KeyboardKeyOf(string action)
        => action == WorldMap && (Key)Bindings[action] == Key.M && Bindings.Actions.All(a => (Key)Bindings[a] != Key.Semicolon) ? "M" : KeyName(Fixed.TryGetValue(action, out Key key) ? key : (Key)Bindings[action]);

    /// <summary>Les quatre touches de déplacement : « ZQSD », « WASD » ou celles choisies par le joueur.</summary>
    public static string MoveKeys
    {
        get
        {
            if (OnPad)
            {
                return "STICK GAUCHE";
            }

            string[] keys = { KeyOf(MoveForward), KeyOf(MoveLeft), KeyOf(MoveBack), KeyOf(MoveRight) };
            return string.Join(keys.All(k => k.Length == 1) ? string.Empty : " ", keys);
        }
    }

    public static string KeyName(Key physical)
    {
        switch (physical)
        {
            case Key.Space: return "ESPACE";
            case Key.Enter: return "ENTRÉE";
            case Key.Escape: return "ÉCHAP";
            case Key.Tab: return "TAB";
            case Key.Shift: return "MAJ";
            case Key.Ctrl: return "CTRL";
            case Key.Alt: return "ALT";
            case Key.Capslock: return "VERR. MAJ";
        }

        if (Layout == KeyboardLayout.Auto && DisplayServer.GetName() != "headless")
        {
            // Le système connaît la vraie lettre, même sur une autre disposition (QWERTZ, BÉPO…).
            return OS.GetKeycodeString(DisplayServer.KeyboardGetLabelFromPhysical(physical)).ToUpperInvariant();
        }

        return physical is > Key.Space and < Key.Asciitilde
            ? KeyBindings.Letter((char)physical, Layout == KeyboardLayout.Auto ? DetectLayout() : Layout).ToString()
            : OS.GetKeycodeString(physical).ToUpperInvariant();
    }

    private static void SetKeys(string action, params Key[] physicalKeys)
    {
        if (InputMap.HasAction(action))
        {
            InputMap.ActionEraseEvents(action);
        }
        else
        {
            InputMap.AddAction(action);
        }

        foreach (Key key in physicalKeys)
        {
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;

namespace Isekai.Simulation.Town;

/// <summary>Rang d'aventurier, du plus bas (F) au plus haut (S), comme dans les isekai (§10).</summary>
public enum AdventurerRank
{
    F,
    E,
    D,
    C,
    B,
    A,
    S,
}

/// <summary>Nature d'une quête de la guilde.</summary>
public enum QuestKind
{
    /// <summary>Tuer un certain nombre de monstres d'une espèce (comptés après l'acceptation).</summary>
    Hunt,

    /// <summary>Rapporter des objets (retirés du sac quand on rend la quête).</summary>
    Gather,

    /// <summary>Abattre un alpha précis (la cible est son territoire).</summary>
    Alpha,

    /// <summary>Vider un repaire de bandits.</summary>
    Raid,

    /// <summary>Mener un marchand à bon port.</summary>
    Escort,

    /// <summary>Vider des salles d'un donjon.</summary>
    Delve,

    /// <summary>Mener une enquête jusqu'à un nom (la cible est l'histoire).</summary>
    Inquiry,
}

/// <summary>Une quête du tableau de la guilde (données, éditées en <c>.tres</c>).</summary>
/// <param name="Id">Identifiant stable (sauvegarde).</param>
/// <param name="Title">Titre affiché au tableau.</param>
/// <param name="Description">Texte de l'annonce.</param>
/// <param name="Kind">Chasse ou collecte.</param>
/// <param name="TargetId">Espèce de monstre (chasse) ou objet (collecte).</param>
/// <param name="Count">Nombre de monstres ou d'objets demandés.</param>
/// <param name="MinRank">Rang de la quête : on l'accepte à un rang d'écart au plus (nom gardé pour les sauvegardes).</param>
/// <param name="RewardGold">Couronnes versées en la rendant.</param>
/// <param name="RewardXp">XP de personnage gagnée en la rendant.</param>
/// <param name="RankPoints">Points de rang gagnés en la rendant.</param>
/// <param name="RenewSeconds">Temps de jeu avant qu'elle revienne au tableau, une fois rendue.</param>
public sealed record QuestDefinition(
    string Id,
    string Title,
    string Description,
    QuestKind Kind,
    string TargetId,
    int Count,
    AdventurerRank MinRank,
    int RewardGold,
    int RewardXp,
    int RankPoints,
    double RenewSeconds)
{
    /// <summary>Combien il y en a vraiment, si l'auteur a menti ou s'est trompé (0 : il dit vrai).</summary>
    public int TrueCount { get; init; }

    /// <summary>Ce qu'on découvre sur place quand le compte n'y est pas.</summary>
    public string Reveal { get; init; } = string.Empty;

    /// <summary>Quête urgente, lancée par la guilde quand le monde l'exige : mieux payée, elle disparaît quand le danger passe.</summary>
    public bool Urgent { get; init; }

    /// <summary>Contrat unique : une fois rendu, il ne revient jamais, et personne d'autre que le héros ne le prend.</summary>
    public bool Once { get; init; }

    /// <summary>Village où elle est affichée, pour une quête née en cours de partie.</summary>
    public string Village { get; init; } = string.Empty;

    /// <summary>L'auteur a menti (ou mal compté).</summary>
    public bool IsLying => TrueCount > Count;
}

/// <summary>Où en est une quête pour le héros.</summary>
public enum QuestStatus
{
    /// <summary>À plus d'un rang d'écart de celui du héros.</summary>
    Locked,

    /// <summary>Rendue récemment : le tableau ne la propose pas encore à nouveau.</summary>
    Renewing,

    /// <summary>Au tableau, prête à être acceptée.</summary>
    Available,

    /// <summary>Acceptée, pas encore remplie.</summary>
    Active,

    /// <summary>Remplie : à rendre à la guilde.</summary>
    Ready,
}

/// <summary>Ce que rapporte une quête rendue.</summary>
/// <remarks><c>Exam</c> : rang dont l'épreuve vient de s'ouvrir.</remarks>
public sealed record QuestReward(int Gold, int Xp, int RankPoints, AdventurerRank? Exam);

/// <summary>
/// La guilde d'aventuriers du village (notes de conception §10) : tableau de quêtes, quêtes en
/// cours et rang d'aventurier.
/// </summary>
/// <remarks>
/// <para>
/// Les quêtes se renouvellent avec le temps : une quête rendue ne revient au tableau qu'après
/// <see cref="QuestDefinition.RenewSeconds"/> secondes de jeu. Avec la fatigue et la faible XP
/// des monstres faibles, c'est le garde-fou contre l'enchaînement des quêtes de bas niveau.
/// </para>
/// <para>
/// Le temps est passé en paramètre (secondes de jeu cumulées, sauvegardées) : la guilde ne lit
/// aucune horloge, elle reste testable et sera facile à confier au serveur (§12).
/// </para>
/// </remarks>
public sealed class Guild
{
    private readonly Dictionary<string, QuestDefinition> _quests;
    private readonly Dictionary<string, int> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _renewAt = new(StringComparer.Ordinal);
    private readonly HashSet<string> _fixed;
    private readonly HashSet<string> _revealed = new(StringComparer.Ordinal);

    /// <param name="quests">Quêtes du tableau, dans l'ordre d'affichage.</param>
    /// <param name="rankThresholds">Points nécessaires pour atteindre E, D, C… (croissants).</param>
    /// <param name="maxActive">Nombre de quêtes qu'on peut mener en même temps.</param>
    /// <param name="save">État sauvegardé (facultatif).</param>
    public Guild(IEnumerable<QuestDefinition> quests, IReadOnlyList<int> rankThresholds, int maxActive = 3, GuildSave? save = null)
    {
        _list = quests.ToList();
        _quests = _list.ToDictionary(q => q.Id, StringComparer.Ordinal);
        _fixed = _quests.Keys.ToHashSet(StringComparer.Ordinal);
        RankThresholds = rankThresholds;
        MaxActive = Math.Max(1, maxActive);
        if (save is null)
        {
            return;
        }

        RankPoints = Math.Max(0, save.RankPoints);
        RankQuests = Math.Max(0, save.RankQuests);
        // Avant les épreuves, les points suffisaient : un rang acquis le reste.
        Rank = save.Rank ?? RankFor(RankPoints, rankThresholds);
        Exam = save.Exam is { } exam && exam.Rank == Rank + 1 ? exam : null;
        foreach (QuestDefinition posted in save.Posted)
        {
            Post(posted);
        }

        // Une quête retirée des données entre deux versions est simplement oubliée.
        foreach (QuestProgressSave active in save.Active.Where(a => _quests.ContainsKey(a.Id)).Take(MaxActive))
        {
            _active[active.Id] = Math.Max(0, active.Progress);
            if (active.Revealed)
            {
                _revealed.Add(active.Id);
            }
        }

        foreach ((string id, double at) in save.RenewAt.Where(kv => _quests.ContainsKey(kv.Key)))
        {
            _renewAt[id] = at;
        }
    }

    public IReadOnlyList<QuestDefinition> Quests => _list;

    private readonly List<QuestDefinition> _list;

    public IReadOnlyList<int> RankThresholds { get; }

    public int MaxActive { get; }

    public int RankPoints { get; private set; }

    /// <summary>Rang acquis. Les points n'ouvrent que l'épreuve du suivant : c'est elle qui fait monter.</summary>
    public AdventurerRank Rank { get; private set; }

    /// <summary>Rang dont l'épreuve est ouverte (<c>null</c> : pas assez de points ou de quêtes, ou rang maximal).</summary>
    public AdventurerRank? OpenExam => RankFor(RankPoints, RankThresholds) > Rank && RankQuests >= QuestsPerRank ? Rank + 1 : null;

    /// <summary>
    /// Quêtes de son propre rang à rendre avant l'épreuve suivante (demande de l'auteur, 30/12/2026) : une seule grosse
    /// récompense ne fait pas un aventurier. Les quêtes d'un rang plus bas rapportent des points, mais n'en sont pas.
    /// </summary>
    public const int QuestsPerRank = 5;

    /// <summary>Quêtes de son rang rendues depuis la dernière promotion.</summary>
    public int RankQuests { get; private set; }

    /// <summary>Chemin fait vers la prochaine épreuve, de 0 à 1 : ce qui manque le plus, des points ou des quêtes.</summary>
    public double RankProgress
    {
        get
        {
            if (NextRankPoints is not { } next)
            {
                return 1;
            }

            int from = (int)Rank == 0 ? 0 : RankThresholds[(int)Rank - 1];
            return Math.Clamp(Math.Min((double)(RankPoints - from) / Math.Max(1, next - from), (double)RankQuests / QuestsPerRank), 0, 1);
        }
    }

    /// <summary>Épreuve commencée hors du village (<c>null</c> : aucune).</summary>
    public ExamSave? Exam { get; private set; }

    /// <summary>Points à atteindre pour le rang suivant (<c>null</c> au rang maximal).</summary>
    public int? NextRankPoints => (int)Rank < RankThresholds.Count && Rank < AdventurerRank.S ? RankThresholds[(int)Rank] : null;

    /// <summary>Quêtes que le héros a sur lui, dans l'ordre du tableau.</summary>
    public IEnumerable<QuestDefinition> ActiveQuests => Quests.Where(q => _active.ContainsKey(q.Id));

    /// <summary>Rang correspondant à un total de points.</summary>
    public static AdventurerRank RankFor(int points, IReadOnlyList<int> thresholds)
    {
        int rank = 0;
        while (rank < thresholds.Count && rank < (int)AdventurerRank.S && points >= thresholds[rank])
        {
            rank++;
        }

        return (AdventurerRank)rank;
    }

    /// <summary>
    /// Avancement d'une quête : monstres tués depuis l'acceptation (chasse) ou objets dans le sac
    /// (collecte), plafonné au nombre demandé.
    /// </summary>
    public int Progress(QuestDefinition quest, Inventory inventory)
    {
        if (!_active.TryGetValue(quest.Id, out int kills))
        {
            return 0;
        }

        int done = quest.Kind == QuestKind.Gather ? inventory.Count(quest.TargetId) : kills;
        return Math.Min(done, CountOf(quest));
    }

    /// <summary>Ce qu'il faut vraiment faire : le compte annoncé, ou le vrai une fois le mensonge découvert.</summary>
    public int CountOf(QuestDefinition quest) => _revealed.Contains(quest.Id) ? quest.TrueCount : quest.Count;

    /// <summary>Prime de la quête : qui a menti sur le travail paie le travail, la guilde y veille.</summary>
    public int GoldOf(QuestDefinition quest) => _revealed.Contains(quest.Id) ? quest.RewardGold * quest.TrueCount / quest.Count : quest.RewardGold;

    /// <summary>
    /// Le compte annoncé est atteint, mais l'auteur avait menti : on découvre le vrai.
    /// </summary>
    /// <returns>Les quêtes dont le mensonge vient d'être découvert.</returns>
    public IReadOnlyList<QuestDefinition> DiscoverLies(Inventory inventory)
    {
        List<QuestDefinition> found = ActiveQuests.Where(q => q.IsLying && !_revealed.Contains(q.Id) && Progress(q, inventory) >= q.Count).ToList();
        found.ForEach(q => _revealed.Add(q.Id));
        return found;
    }

    public QuestStatus StatusOf(QuestDefinition quest, Inventory inventory, double now)
    {
        if (_active.ContainsKey(quest.Id))
        {
            return Progress(quest, inventory) >= CountOf(quest) ? QuestStatus.Ready : QuestStatus.Active;
        }

        if (!QuestBoard.IsNear(Rank, quest.MinRank))
        {
            return QuestStatus.Locked;
        }

        return _renewAt.TryGetValue(quest.Id, out double at) && now < at ? QuestStatus.Renewing : QuestStatus.Available;
    }

    /// <summary>Secondes avant le retour d'une quête au tableau (0 si elle y est).</summary>
    public double RenewsIn(QuestDefinition quest, double now) => _renewAt.TryGetValue(quest.Id, out double at) ? Math.Max(0, at - now) : 0;

    /// <summary>Ce contrat unique est rempli.</summary>
    public bool IsClosed(string questId) => _renewAt.GetValueOrDefault(questId) == double.MaxValue;

    /// <summary>Accepte une quête du tableau, s'il reste une place.</summary>
    /// <param name="questId">La quête.</param>
    /// <param name="inventory">Le sac du héros.</param>
    /// <param name="now">Temps de jeu (s).</param>
    public bool Accept(string questId, Inventory inventory, double now)
    {
        if (!_quests.TryGetValue(questId, out QuestDefinition? quest)
            || _active.Count >= MaxActive
            || StatusOf(quest, inventory, now) != QuestStatus.Available)
        {
            return false;
        }

        _active[questId] = 0;
        _renewAt.Remove(questId);
        return true;
    }

    /// <summary>Abandonne une quête en cours : elle revient au tableau, l'avancement est perdu.</summary>
    public bool Abandon(string questId)
    {
        _revealed.Remove(questId);
        return _active.Remove(questId);
    }

    /// <summary>Le héros a tué un monstre : les quêtes de chasse de cette espèce avancent.</summary>
    /// <returns>Les quêtes qui viennent d'être remplies par ce coup-ci.</returns>
    public IReadOnlyList<QuestDefinition> RecordKill(string monsterId) => Record(QuestKind.Hunt, monsterId);

    /// <summary>Un exploit compte pour les quêtes de cette nature : une bête, un alpha, un repaire, un voyage.</summary>
    public IReadOnlyList<QuestDefinition> Record(QuestKind kind, string target)
    {
        var completed = new List<QuestDefinition>();
        foreach (QuestDefinition quest in ActiveQuests.Where(q => q.Kind == kind && q.TargetId == target).ToList())
        {
            int kills = _active[quest.Id];
            // Un mensonge pas encore découvert : les monstres en trop comptent aussi.
            int goal = Math.Max(CountOf(quest), quest.TrueCount);
            if (kills < goal)
            {
                _active[quest.Id] = kills + 1;
                if (kills + 1 == goal)
                {
                    completed.Add(quest);
                }
            }
        }

        return completed;
    }

    /// <summary>
    /// Rend une quête remplie : retire les objets d'une collecte, ajoute les points de rang et
    /// renvoie la récompense (l'or et l'XP sont à verser par l'appelant). La quête reviendra au
    /// tableau après son délai de renouvellement.
    /// </summary>
    public QuestReward? TurnIn(string questId, Inventory inventory, double now)
    {
        if (!_quests.TryGetValue(questId, out QuestDefinition? quest) || StatusOf(quest, inventory, now) != QuestStatus.Ready)
        {
            return null;
        }

        if (quest.Kind == QuestKind.Gather && !inventory.TryRemove(quest.TargetId, CountOf(quest)))
        {
            return null;
        }

        int gold = GoldOf(quest);
        _active.Remove(questId);
        _revealed.Remove(questId);
        if (IsPosted(questId))
        {
            // Née d'un ennui du monde : elle ne revient que si l'ennui revient.
            Withdraw(questId);
        }
        else
        {
            _renewAt[questId] = quest.Once ? double.MaxValue : now + Math.Max(0, quest.RenewSeconds);
        }

        return new QuestReward(gold, quest.RewardXp, quest.RankPoints, AddRankPoints(quest.RankPoints, quest.MinRank >= Rank ? 1 : 0));
    }

    /// <summary>Points de rang gagnés, à la guilde ou en groupe ; renvoie le rang dont l'épreuve vient de s'ouvrir.</summary>
    /// <param name="points">Points.</param>
    /// <param name="quests">Quêtes de son rang que cela représente.</param>
    public AdventurerRank? AddRankPoints(int points, int quests = 0)
    {
        bool open = OpenExam is not null;
        RankPoints += Math.Max(0, points);
        RankQuests += Math.Max(0, quests);
        return open ? null : OpenExam;
    }

    /// <summary>Commence l'épreuve ouverte.</summary>
    /// <param name="spot">Où attend la bête, pour une chasse.</param>
    public bool BeginExam(Hex.HexCoord spot)
    {
        if (OpenExam is not { } rank || Exam is not null)
        {
            return false;
        }

        Exam = new ExamSave(rank, spot.Q, spot.R);
        return true;
    }

    /// <summary>L'épreuve est réussie ; il reste à la faire valider (<see cref="Promote"/>).</summary>
    public bool PassExam()
    {
        if (Exam is not { Passed: false } exam)
        {
            return false;
        }

        Exam = exam with { Passed = true };
        return true;
    }

    /// <summary>La carte est tamponnée : un rang de plus, un seul à la fois.</summary>
    public AdventurerRank? Promote()
    {
        if (Exam is not { Passed: true } exam)
        {
            return null;
        }

        (Rank, Exam, RankQuests) = (exam.Rank, null, 0);
        return Rank;
    }

    /// <summary>
    /// Affiche une quête créée en cours de partie (directeur du monde) ; remplace celle de même
    /// identifiant si elle n'est pas en cours.
    /// </summary>
    /// <returns>Faux si une quête de même identifiant est en cours ou fait partie des données.</returns>
    public bool Post(QuestDefinition quest)
    {
        if (_fixed.Contains(quest.Id) || _active.ContainsKey(quest.Id))
        {
            return false;
        }

        Withdraw(quest.Id);
        _list.Add(quest);
        _quests[quest.Id] = quest;
        return true;
    }

    /// <summary>Retire une quête affichée par le directeur (pas si le héros l'a acceptée).</summary>
    public bool Withdraw(string questId)
    {
        if (_fixed.Contains(questId) || _active.ContainsKey(questId) || !_quests.Remove(questId))
        {
            return false;
        }

        _list.RemoveAll(q => q.Id == questId);
        _renewAt.Remove(questId);
        return true;
    }

    /// <summary>Vrai si la quête a été créée en cours de partie (pas dans les données).</summary>
    public bool IsPosted(string questId) => _quests.ContainsKey(questId) && !_fixed.Contains(questId);

    /// <summary>Photographie pour la sauvegarde.</summary>
    public GuildSave Capture() => new()
    {
        Posted = _list.Where(q => !_fixed.Contains(q.Id)).ToList(),
        RankPoints = RankPoints,
        RankQuests = RankQuests,
        Rank = Rank,
        Exam = Exam,
        Active = ActiveQuests.Select(q => new QuestProgressSave(q.Id, _active[q.Id], _revealed.Contains(q.Id))).ToList(),
        RenewAt = _renewAt.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(kv => kv.Key, kv => kv.Value),
    };
}

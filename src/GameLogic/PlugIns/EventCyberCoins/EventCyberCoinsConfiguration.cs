// <copyright file="EventCyberCoinsConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;

using MUnique.OpenMU.DataModel.Composition;

/// <summary>
/// The configuration of the <see cref="EventCyberCoinsPlugIn"/>.
/// </summary>
public class EventCyberCoinsConfiguration
{
    /// <summary>
    /// The reason of the transactions of the cash shop.
    /// </summary>
    public const string Reason = "event";

    /// <summary>
    /// The time zone of Argentina, in which the day ends at midnight.
    /// </summary>
    public const string ArgentinaTimeZoneId = "America/Argentina/Buenos_Aires";

    /// <summary>
    /// Gets the default configuration of MU Cyber, without the monsters (they need the definitions of the game configuration).
    /// Kanturu pays with the death of the Nightmare (a monster to all players on the map), because its game only ends
    /// when the Tower of Refinement closes, long after the battle.
    /// </summary>
    public static EventCyberCoinsConfiguration Default => new()
    {
        MiniGames = new List<EventCyberCoinsMiniGame>
        {
            new() { MiniGameType = MiniGameType.BloodCastle, Coins = 10, RequiredSuccess = MiniGameSuccessFlags.WinnerOrInWinningParty, BonusCoins = 10, Bonus = EventCyberCoinsBonusReceiver.Winner },
            new() { MiniGameType = MiniGameType.DevilSquare, Coins = 5, RequiredSuccess = MiniGameSuccessFlags.Alive, BonusCoins = 15, Bonus = EventCyberCoinsBonusReceiver.HighestScore },
            new() { MiniGameType = MiniGameType.ChaosCastle, Coins = 25, RequiredSuccess = MiniGameSuccessFlags.Winner },
            new() { MiniGameType = MiniGameType.Doppelganger, Coins = 10, RequiredSuccess = MiniGameSuccessFlags.Alive, RequiresAccomplishment = true },
        },
        BossEncounters = new List<EventCyberCoinsBossEncounter>
        {
            new() { EncounterName = EventCyberCoinsBossEncounter.Wildcard, ParticipationCoins = 15, FirstPlaceCoins = 30, SecondPlaceCoins = 15, ThirdPlaceCoins = 15 },
        },
    };

    /// <summary>
    /// Gets or sets the maximum of coins which an account can get per day from this plugin.
    /// </summary>
    [Display(Name = "Tope diario", Description = "Máximo de Cyber Coins por cuenta y por día, sumando todos los eventos de este plugin. El día se corta a la medianoche de \"Zona horaria\". 0 = sin tope.")]
    [Range(0, 100_000)]
    public int DailyLimit { get; set; } = 100;

    /// <summary>
    /// Gets or sets the time zone in which the day ends at midnight.
    /// </summary>
    [Display(Name = "Zona horaria", Description = "Zona horaria del corte del día del tope (IANA o Windows). Vacía o inválida = Argentina (UTC-3).")]
    public string? TimeZoneId { get; set; } = ArgentinaTimeZoneId;

    /// <summary>
    /// Gets or sets a value indicating whether the actions while the MU Helper is running count.
    /// </summary>
    [Display(Name = "Cuenta el MU Helper", Description = "Si está activado, también cobran los que tienen el MU Helper encendido. El offlevel y los bots nunca cobran.")]
    public bool CountMuHelperActivity { get; set; }

    /// <summary>
    /// Gets or sets the message for the player who got coins. {0} are the coins, {1} the event.
    /// </summary>
    [Display(Name = "Mensaje", Description = "Aviso en pantalla al cobrar. {0} = Cyber Coins, {1} = evento.")]
    public string Message { get; set; } = "+{0} Cyber Coins ({1})";

    /// <summary>
    /// Gets or sets the message for the player who reached the daily limit. {0} is the limit.
    /// </summary>
    [Display(Name = "Mensaje de tope", Description = "Aviso al llegar al tope diario (una vez por día). {0} = tope.")]
    public string DailyLimitReachedMessage { get; set; } = "Llegaste al tope diario de {0} Cyber Coins por eventos. Mañana podés seguir sumando.";

    /// <summary>
    /// Gets or sets the coins of the mini games.
    /// </summary>
    [Display(Name = "Eventos", Description = "Cyber Coins al terminar un evento (Blood Castle, Devil Square, Chaos Castle, Kanturu, Doppelganger...).")]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<EventCyberCoinsMiniGame> MiniGames { get; set; } = new List<EventCyberCoinsMiniGame>();

    /// <summary>
    /// Gets or sets the coins of the boss encounters.
    /// </summary>
    [Display(Name = "Jefes", Description = "Cyber Coins de los encuentros de jefe (Boss Encounters) que terminan con el jefe muerto. El ranking es por daño.")]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<EventCyberCoinsBossEncounter> BossEncounters { get; set; } = new List<EventCyberCoinsBossEncounter>();

    /// <summary>
    /// Gets or sets the coins for killing monsters.
    /// </summary>
    [Display(Name = "Monstruos", Description = "Cyber Coins por matar monstruos específicos: jefes dorados, Red Dragon, White Wizard, Cursed Santa, Selupan y Nightmare de Kanturu (a todos los del mapa).")]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<EventCyberCoinsMonster> Monsters { get; set; } = new List<EventCyberCoinsMonster>();

    /// <summary>
    /// Gets the entry of a boss encounter: the one with its name, otherwise the <see cref="EventCyberCoinsBossEncounter.Wildcard"/>.
    /// </summary>
    /// <param name="encounterName">The name of the encounter.</param>
    /// <returns>The entry, if any.</returns>
    public EventCyberCoinsBossEncounter? GetBossEncounter(string encounterName)
    {
        return this.BossEncounters.FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.EncounterName) && e.EncounterName.Trim() != EventCyberCoinsBossEncounter.Wildcard && string.Equals(e.EncounterName.Trim(), encounterName, StringComparison.OrdinalIgnoreCase))
               ?? this.BossEncounters.FirstOrDefault(e => string.IsNullOrWhiteSpace(e.EncounterName) || e.EncounterName.Trim() == EventCyberCoinsBossEncounter.Wildcard);
    }
}

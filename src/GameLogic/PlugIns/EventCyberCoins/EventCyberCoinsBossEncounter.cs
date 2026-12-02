// <copyright file="EventCyberCoinsBossEncounter.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;

/// <summary>
/// The Cyber Coins of a boss encounter which ends with the boss defeated.
/// </summary>
public class EventCyberCoinsBossEncounter
{
    /// <summary>
    /// The name of the entry which applies to all encounters without an own entry.
    /// </summary>
    public const string Wildcard = "*";

    /// <summary>
    /// Gets or sets the name of the encounter; <see cref="Wildcard"/> for all encounters without an own entry.
    /// </summary>
    [Display(Name = "Encuentro", Description = "Nombre del encuentro de jefe, como en Boss Encounters. \"*\" = todos los que no tienen entrada propia.")]
    public string EncounterName { get; set; } = Wildcard;

    /// <summary>
    /// Gets or sets the coins for each participant.
    /// </summary>
    [Display(Name = "Por participar", Description = "Para cada jugador con el daño o la curación mínimos del encuentro, si el jefe muere.")]
    [Range(0, 10_000)]
    public int ParticipationCoins { get; set; }

    /// <summary>
    /// Gets or sets the additional coins for the first place of the damage.
    /// </summary>
    [Display(Name = "Extra puesto 1", Description = "Además, para el que más daño hizo.")]
    [Range(0, 10_000)]
    public int FirstPlaceCoins { get; set; }

    /// <summary>
    /// Gets or sets the additional coins for the second place of the damage.
    /// </summary>
    [Display(Name = "Extra puesto 2")]
    [Range(0, 10_000)]
    public int SecondPlaceCoins { get; set; }

    /// <summary>
    /// Gets or sets the additional coins for the third place of the damage.
    /// </summary>
    [Display(Name = "Extra puesto 3")]
    [Range(0, 10_000)]
    public int ThirdPlaceCoins { get; set; }

    /// <summary>
    /// Gets the additional coins of a place.
    /// </summary>
    /// <param name="rank">The place, starting with 1.</param>
    /// <returns>The additional coins.</returns>
    public int GetPlaceCoins(int rank) => rank switch
    {
        1 => this.FirstPlaceCoins,
        2 => this.SecondPlaceCoins,
        3 => this.ThirdPlaceCoins,
        _ => 0,
    };

    /// <inheritdoc />
    public override string ToString() => this.EncounterName;
}

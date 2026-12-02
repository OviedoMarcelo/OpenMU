// <copyright file="EventCyberCoinsMonster.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;

/// <summary>
/// The Cyber Coins for killing a monster, e.g. the bosses of the invasions or Selupan.
/// </summary>
public class EventCyberCoinsMonster
{
    /// <summary>
    /// Gets or sets the monster.
    /// </summary>
    [Display(Name = "Monstruo")]
    public virtual MonsterDefinition? Monster { get; set; }

    /// <summary>
    /// Gets or sets the coins for each kill.
    /// </summary>
    [Display(Name = "Cyber Coins")]
    [Range(0, 10_000)]
    public int Coins { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether all players on the map get the coins, instead of only the killer.
    /// </summary>
    [Display(Name = "A todos los del mapa", Description = "Si está activado, cobran todos los jugadores que están en el mapa cuando muere (p. ej. Selupan). Si no, solo el que lo mata.")]
    public bool AllPlayersOnMap { get; set; }

    /// <inheritdoc />
    public override string ToString() => this.Monster?.ToString() ?? string.Empty;
}

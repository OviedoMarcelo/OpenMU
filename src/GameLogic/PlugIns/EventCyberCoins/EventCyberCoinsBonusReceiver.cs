// <copyright file="EventCyberCoinsBonusReceiver.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;

/// <summary>
/// Who gets the additional Cyber Coins of a mini game.
/// </summary>
public enum EventCyberCoinsBonusReceiver
{
    /// <summary>
    /// Nobody.
    /// </summary>
    [Display(Name = "Nadie")]
    None = 0,

    /// <summary>
    /// The winner of the game, e.g. the player who delivered the weapon in Blood Castle.
    /// </summary>
    [Display(Name = "Ganador")]
    Winner = 1,

    /// <summary>
    /// The player with the highest score who is alive at the end, e.g. the first of the ranking of Devil Square.
    /// </summary>
    [Display(Name = "Mejor puntaje")]
    HighestScore = 2,
}

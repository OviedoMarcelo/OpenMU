// <copyright file="EventCyberCoinsMiniGame.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;

/// <summary>
/// The Cyber Coins of a mini game (Blood Castle, Devil Square, Chaos Castle, Kanturu, Doppelganger...).
/// </summary>
public class EventCyberCoinsMiniGame
{
    /// <summary>
    /// Gets or sets the type of the mini game.
    /// </summary>
    [Display(Name = "Evento")]
    public MiniGameType MiniGameType { get; set; }

    /// <summary>
    /// Gets or sets the coins for the players who stayed in the game until its end and fulfill the <see cref="RequiredSuccess"/>.
    /// </summary>
    [Display(Name = "Cyber Coins", Description = "Para cada jugador que sigue en el evento cuando termina y cumple \"Éxito requerido\" (y \"Requiere evento cumplido\").")]
    [Range(0, 10_000)]
    public int Coins { get; set; }

    /// <summary>
    /// Gets or sets the required success of a player to get the <see cref="Coins"/>.
    /// </summary>
    [Display(Name = "Éxito requerido", Description = "Igual que en los premios del evento. Blood Castle: WinnerOrInWinningParty, Devil Square: Alive, Chaos Castle: Winner. None = todos los que terminan.")]
    public MiniGameSuccessFlags RequiredSuccess { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the goal of the event has to be accomplished, e.g. the Nightmare of Kanturu killed.
    /// </summary>
    [Display(Name = "Requiere evento cumplido", Description = "Solo paga si se cumplió el objetivo del evento: Blood Castle con el arma entregada, Kanturu con Nightmare muerto (mejor pagar Kanturu con el monstruo Nightmare: el evento termina recién cuando cierra la Torre), Doppelganger sin monstruos en el círculo.")]
    public bool RequiresAccomplishment { get; set; }

    /// <summary>
    /// Gets or sets the additional coins for the best player, see <see cref="Bonus"/>.
    /// </summary>
    [Display(Name = "Cyber Coins extra", Description = "Además, para el mejor jugador según \"Extra para\".")]
    [Range(0, 10_000)]
    public int BonusCoins { get; set; }

    /// <summary>
    /// Gets or sets who gets the <see cref="BonusCoins"/>.
    /// </summary>
    [Display(Name = "Extra para", Description = "Ganador: el ganador del evento (en Blood Castle, el que entrega el arma). Mejor puntaje: el 1.º del ranking (Devil Square).")]
    public EventCyberCoinsBonusReceiver Bonus { get; set; }

    /// <inheritdoc />
    public override string ToString() => this.MiniGameType.ToString();
}

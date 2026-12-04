// <copyright file="VipConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.Vip;

using MUnique.OpenMU.GameLogic.PlugIns.EventCyberCoins;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// The configuration of the <see cref="VipPlugIn"/>.
/// </summary>
public class VipConfiguration
{
    /// <summary>
    /// Gets or sets the multiplier of the experience (and master experience) of VIP accounts.
    /// </summary>
    [Display(Name = "Multiplicador de experiencia", Description = "Experiencia (y experiencia master) de las cuentas VIP. 1.10 = +10%. 1.00 = sin bonus.")]
    [Range(1.0, 10.0)]
    public float ExperienceMultiplier { get; set; } = 1.10f;

    /// <summary>
    /// Gets or sets the discount in percent on the prices of the cash shop for VIP accounts.
    /// </summary>
    [Display(Name = "Descuento en la tienda (%)", Description = "Cuánto menos pagan las cuentas VIP en la tienda de Cyber Coins (tecla X). La tienda muestra el precio normal; al comprar se cobra con el descuento. El VIP mismo no tiene descuento. 0 = sin descuento.")]
    [Range(0, 90)]
    public int CashShopDiscountPercent { get; set; } = 10;

    /// <summary>
    /// Gets or sets a value indicating whether VIP accounts get the premium rewards of the season pass.
    /// </summary>
    [Display(Name = "Incluye el pase premium", Description = "Mientras la cuenta es VIP, recibe los premios premium del pase de temporada (también de los niveles que ya alcanzó). Además tiene que estar activado \"Premium habilitado\" en el pase. Los premios cobrados quedan aunque el VIP venza.")]
    public bool IncludesSeasonPassPremium { get; set; } = true;

    /// <summary>
    /// Gets or sets the time zone in which the end of the VIP is shown to the players.
    /// </summary>
    [Display(Name = "Zona horaria", Description = "En la que se muestra a los jugadores cuándo vence el VIP, p. ej. America/Argentina/Buenos_Aires.")]
    public string? TimeZoneId { get; set; } = EventCyberCoinsConfiguration.ArgentinaTimeZoneId;

    /// <summary>
    /// Gets or sets the message when the VIP has been activated or extended.
    /// </summary>
    [Display(Name = "Mensaje de VIP activado", Description = "{0} = cuándo vence.")]
    public LocalizedString ActivatedMessage { get; set; } = "¡Ya sos VIP! Tu VIP vence el {0}. Escribí /vip para ver tus beneficios.";

    /// <summary>
    /// Gets or sets the message which VIP players see when they enter the game.
    /// </summary>
    [Display(Name = "Mensaje al entrar", Description = "Se muestra a las cuentas VIP al entrar al juego. {0} = cuándo vence. Vacío = sin mensaje.")]
    public LocalizedString WelcomeMessage { get; set; } = "Sos VIP hasta el {0}.";

    /// <summary>
    /// Gets or sets the message when a VIP player bought something with the discount.
    /// </summary>
    [Display(Name = "Mensaje de descuento", Description = "Se muestra al comprar con el descuento VIP. {0} = precio cobrado, {1} = precio normal.")]
    public LocalizedString DiscountMessage { get; set; } = "Precio VIP: pagaste {0} en vez de {1}.";
}

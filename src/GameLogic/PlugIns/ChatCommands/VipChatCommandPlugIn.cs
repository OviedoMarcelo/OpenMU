// <copyright file="VipChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Globalization;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;
using MUnique.OpenMU.GameLogic.PlugIns.Vip;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Shows until when the account is VIP and what the VIP gives.
/// </summary>
[Guid("2E8B5D14-7C3A-4F96-B1D0-5A9E6C3F8B27")]
[PlugIn]
[Display(Name = "/vip", Description = "Muestra hasta cuándo la cuenta es VIP y qué beneficios tiene.")]
[ChatCommandHelp(Command, typeof(EmptyChatCommandArgs), CharacterStatus.Normal)]
public class VipChatCommandPlugIn : ChatCommandPlugInBase<EmptyChatCommandArgs>
{
    private const string Command = "/vip";

    /// <inheritdoc />
    public override string Key => Command;

    /// <inheritdoc />
    public override CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    protected override async ValueTask DoHandleCommandAsync(Player player, EmptyChatCommandArgs arguments)
    {
        if (VipPlugIn.GetActivePlugIn(player.GameContext) is not { Configuration: { } configuration } vip)
        {
            await player.ShowBlueMessageAsync("El VIP no está disponible.").ConfigureAwait(false);
            return;
        }

        var benefits = new List<string>();
        if (configuration.ExperienceMultiplier > 1f)
        {
            benefits.Add($"+{Math.Round((configuration.ExperienceMultiplier - 1f) * 100).ToString(CultureInfo.InvariantCulture)}% de experiencia");
        }

        if (configuration.CashShopDiscountPercent > 0)
        {
            benefits.Add($"{configuration.CashShopDiscountPercent}% de descuento en la tienda");
        }

        if (configuration.IncludesSeasonPassPremium)
        {
            benefits.Add("los premios premium del pase");
        }

        var benefitText = benefits.Count == 0 ? string.Empty : $" Beneficios: {string.Join(", ", benefits)}.";
        if (await vip.GetEndAsync(player).ConfigureAwait(false) is { } end && vip.IsVip(player))
        {
            await player.ShowBlueMessageAsync($"Sos VIP hasta el {vip.FormatTime(end)}.{benefitText}").ConfigureAwait(false);
        }
        else
        {
            await player.ShowBlueMessageAsync($"No sos VIP. Lo podés comprar en la tienda (tecla X).{benefitText}").ConfigureAwait(false);
        }
    }
}

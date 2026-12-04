// <copyright file="VipState.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.Vip;

/// <summary>
/// What the <see cref="VipPlugIn"/> knows about the VIP of the account of a player.
/// </summary>
internal sealed class VipState
{
    /// <summary>
    /// Gets or sets the end of the VIP (UTC); <c>null</c>, if the account never was VIP.
    /// </summary>
    public DateTime? EndUtc { get; set; }
}

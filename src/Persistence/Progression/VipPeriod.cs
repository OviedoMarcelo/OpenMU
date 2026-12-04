// <copyright file="VipPeriod.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Progression;

/// <summary>
/// A period in which an account is VIP, e.g. a month bought in the cash shop.
/// A new period starts when the last one ends, so that buying again extends the VIP.
/// </summary>
public class VipPeriod
{
    /// <summary>
    /// Gets or sets what the period comes from, e.g. "cashshop:123" for an item of the storage of the cash shop.
    /// Each source gives a period only once.
    /// </summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the identifier of the account.
    /// </summary>
    public Guid AccountId { get; set; }

    /// <summary>
    /// Gets or sets the start of the period (UTC).
    /// </summary>
    public DateTime StartsAt { get; set; }

    /// <summary>
    /// Gets or sets the end of the period (UTC, exclusive).
    /// </summary>
    public DateTime EndsAt { get; set; }

    /// <summary>
    /// Gets or sets when the period has been added (UTC).
    /// </summary>
    public DateTime CreatedAt { get; set; }
}

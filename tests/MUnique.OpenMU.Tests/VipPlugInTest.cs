// <copyright file="VipPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Threading;
using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.CashShop;
using MUnique.OpenMU.GameLogic.PlugIns.Vip;
using MUnique.OpenMU.GameLogic.Views.CashShop;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.CashShop;
using MUnique.OpenMU.Persistence.Progression;
using ItemDefinition = MUnique.OpenMU.Persistence.BasicModel.ItemDefinition;

/// <summary>
/// Tests for the <see cref="VipPlugIn"/>.
/// </summary>
[TestFixture]
public class VipPlugInTest
{
    private const int VipProduct = 1301;
    private const int JewelProduct = 1001;

    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Tests that buying again adds the days to the end of the current VIP, and that a source counts only once.
    /// </summary>
    [Test]
    public async Task ExtendingAddsToTheCurrentEndAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        var vip = CreateVip(player);

        Assert.That(await vip.ExtendAsync(player, 30, "a").ConfigureAwait(false), Is.EqualTo(Now.AddDays(30)));
        Assert.That(await vip.ExtendAsync(player, 30, "b").ConfigureAwait(false), Is.EqualTo(Now.AddDays(60)));
        Assert.That(await vip.ExtendAsync(player, 30, "b").ConfigureAwait(false), Is.Null, "A source counts only once.");
        Assert.That(await vip.GetEndAsync(player).ConfigureAwait(false), Is.EqualTo(Now.AddDays(60)));
        Assert.That(vip.IsVip(player), Is.True);
    }

    /// <summary>
    /// Tests that a VIP which ended gives no experience and no discount, and that a new one starts now.
    /// </summary>
    [Test]
    public async Task EndedVipGivesNothingAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        var vip = CreateVip(player);
        await vip.ExtendAsync(player, 30, "a").ConfigureAwait(false);

        Assert.That(await CalculateExperienceAsync(vip, player).ConfigureAwait(false), Is.EqualTo(110).Within(0.01));
        Assert.That(vip.GetCashShopPrice(player, 1000), Is.EqualTo(900));

        var later = Now.AddDays(31);
        vip.UtcNow = () => later;
        Assert.That(vip.IsVip(player), Is.False);
        Assert.That(await CalculateExperienceAsync(vip, player).ConfigureAwait(false), Is.EqualTo(100));
        Assert.That(vip.GetCashShopPrice(player, 1000), Is.EqualTo(1000));
        Assert.That(VipPlugIn.HasSeasonPassPremium(player), Is.False);

        Assert.That(await vip.ExtendAsync(player, 30, "b").ConfigureAwait(false), Is.EqualTo(later.AddDays(30)));
    }

    /// <summary>
    /// Tests that the VIP is loaded when it's not known yet, e.g. for offline leveling, which doesn't enter the world.
    /// </summary>
    [Test]
    public async Task VipIsLoadedWhenNeededAsync()
    {
        var repository = new InMemoryProgressionRepository();
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        await repository.ExtendVipAsync(player.Account!.GetId(), TimeSpan.FromDays(30), "a", Now).ConfigureAwait(false);
        var vip = CreateVip(player, repository);

        Assert.That(await CalculateExperienceAsync(vip, player).ConfigureAwait(false), Is.EqualTo(110).Within(0.01));
        Assert.That(VipPlugIn.HasSeasonPassPremium(player), Is.True);
    }

    /// <summary>
    /// Tests that buying the VIP in the cash shop activates it right away, without discount,
    /// and that VIP accounts pay less for the other products.
    /// </summary>
    [Test]
    public async Task VipIsBoughtInTheCashShopAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        var vip = CreateVip(player);
        var repository = new InMemoryCashShopRepository();
        var cashShop = CreateCashShop(player, repository);
        var accountId = player.Account!.GetId();
        await repository.AddPointsAsync(accountId, 1000, "test").ConfigureAwait(false);

        Assert.That(await cashShop.BuyAsync(player, JewelProduct, 0).ConfigureAwait(false), Is.EqualTo(CashShopBuyResult.Success));
        Assert.That(await repository.GetPointsAsync(accountId).ConfigureAwait(false), Is.EqualTo(900), "No discount without VIP.");

        Assert.That(await cashShop.BuyAsync(player, VipProduct, 0).ConfigureAwait(false), Is.EqualTo(CashShopBuyResult.Success));
        Assert.That(await repository.GetPointsAsync(accountId).ConfigureAwait(false), Is.EqualTo(600), "No discount on the VIP itself.");
        Assert.That(vip.IsVip(player), Is.True);
        Assert.That(await vip.GetEndAsync(player).ConfigureAwait(false), Is.EqualTo(Now.AddDays(30)));
        var (storage, _) = await repository.LoadStorageAsync(accountId, 0, 10).ConfigureAwait(false);
        Assert.That(storage.Select(i => i.PackageSeq), Is.EqualTo(new[] { JewelProduct }), "The VIP doesn't wait in the storage.");

        Assert.That(await cashShop.BuyAsync(player, JewelProduct, 0).ConfigureAwait(false), Is.EqualTo(CashShopBuyResult.Success));
        Assert.That(await repository.GetPointsAsync(accountId).ConfigureAwait(false), Is.EqualTo(510), "10% less as VIP.");
    }

    /// <summary>
    /// Tests that the VIP waits in the storage when it couldn't be activated, and that it can be used later once.
    /// </summary>
    [Test]
    public async Task VipWaitsInTheStorageWhenItFailsAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        var progression = new Mock<IProgressionRepository>();
        progression.SetupSequence(r => r.ExtendVipAsync(It.IsAny<Guid>(), It.IsAny<TimeSpan>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database down"))
            .ReturnsAsync(Now.AddDays(30));
        var vip = CreateVip(player, progression.Object);
        var repository = new InMemoryCashShopRepository();
        var cashShop = CreateCashShop(player, repository);
        var accountId = player.Account!.GetId();
        await repository.AddPointsAsync(accountId, 1000, "test").ConfigureAwait(false);

        Assert.That(await cashShop.BuyAsync(player, VipProduct, 0).ConfigureAwait(false), Is.EqualTo(CashShopBuyResult.Success));
        Assert.That(vip.IsVip(player), Is.False);
        var (storage, _) = await repository.LoadStorageAsync(accountId, 0, 10).ConfigureAwait(false);
        Assert.That(storage, Has.Count.EqualTo(1), "The VIP waits in the storage.");

        Assert.That(await cashShop.ConsumeAsync(player, storage[0].Id).ConfigureAwait(false), Is.EqualTo(CashShopConsumeResult.Success));
        Assert.That(vip.IsVip(player), Is.True);
        Assert.That(await cashShop.ConsumeAsync(player, storage[0].Id).ConfigureAwait(false), Is.EqualTo(CashShopConsumeResult.NotFound));
        progression.Verify(r => r.ExtendVipAsync(accountId, TimeSpan.FromDays(30), $"cashshop:{storage[0].Id}", Now, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    /// <summary>
    /// Tests that the VIP can't be bought while the plugin isn't active.
    /// </summary>
    [Test]
    public async Task VipIsNotSoldWithoutThePlugInAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        var repository = new InMemoryCashShopRepository();
        var cashShop = CreateCashShop(player, repository);
        var accountId = player.Account!.GetId();
        await repository.AddPointsAsync(accountId, 1000, "test").ConfigureAwait(false);

        Assert.That(await cashShop.BuyAsync(player, VipProduct, 0).ConfigureAwait(false), Is.EqualTo(CashShopBuyResult.NotAvailable));
        Assert.That(await repository.GetPointsAsync(accountId).ConfigureAwait(false), Is.EqualTo(1000));
    }

    private static async ValueTask<double> CalculateExperienceAsync(VipPlugIn vip, Player player)
    {
        var args = new ExperienceCalculationArgs(new Mock<IAttackable>().Object, false, 100);
        await vip.CalculateExperienceAsync(player, args).ConfigureAwait(false);
        return args.Experience;
    }

    private static VipPlugIn CreateVip(Player player, IProgressionRepository? repository = null)
    {
        var vip = new VipPlugIn(repository ?? new InMemoryProgressionRepository()) { Configuration = new VipConfiguration(), UtcNow = () => Now };
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IPlayerStateChangedPlugIn>(vip);
        return vip;
    }

    private static CashShopPlugIn CreateCashShop(Player player, ICashShopRepository repository)
    {
        var jewel = new ItemDefinition { Group = 12, Number = 30, Name = "Packed Jewel of Bless", Width = 1, Height = 1, Durability = 1 };
        player.GameContext.Configuration.Items.Add(jewel);
        var configuration = new CashShopConfiguration();
        configuration.Products.Add(new CashShopProductDefinition { Number = JewelProduct, Tab = "Extras", Category = "Joyas", Item = jewel, Price = 100 });
        configuration.Products.Add(new CashShopProductDefinition { Number = VipProduct, Tab = "Extras", Category = "VIP", Name = "VIP 30 días", Type = CashShopProductType.Vip, Item = jewel, Price = 300, VipDays = 30 });
        var cashShop = new CashShopPlugIn(repository) { Configuration = configuration };
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IPlayerStateChangedPlugIn>(cashShop);
        return cashShop;
    }

    private static async ValueTask<Player> CreatePlayerAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Account = new Persistence.BasicModel.Account { Id = Guid.NewGuid(), LoginName = "test" };
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        return player;
    }
}

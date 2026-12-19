using System.Data;
using System.Data.Common;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace IRLMMO.Tests;

[Collection(Phase78APostgreSqlIntegrationCollection.CollectionName)]
[Trait("Category", "PostgreSqlIntegration")]
public sealed class RewardTransferChecks(Phase78APostgreSqlIntegrationFixture fixture)
{
    // Start both transactions against the same committed state before either
    // service can write. PostgreSQL retries get a new snapshot without waiting.
    private sealed class Overlap : DbTransactionInterceptor
    {
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int arrivals;

        public override async ValueTask<DbTransaction> TransactionStartedAsync(
            DbConnection connection, TransactionEndEventData eventData, DbTransaction result,
            CancellationToken cancellationToken = default)
        {
            Assert.Equal(IsolationLevel.Serializable, result.IsolationLevel);
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = result;
            cmd.CommandText = "SELECT txid_current_snapshot()::text";
            await cmd.ExecuteScalarAsync(cancellationToken);
            if (Interlocked.Increment(ref arrivals) == 2) ready.TrySetResult();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            return result;
        }

        public void Check() => Assert.True(arrivals >= 2, "Both transactions must reach the barrier.");
    }

    private sealed class TestInterruption : Exception { }
    private sealed class StopBeforeCommit : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default) => throw new TestInterruption();
    }

    private IrlmmoDbContext Open(DbTransactionInterceptor? interceptor)
    {
        if (interceptor == null) return fixture.CreateDbContext();
        // Use the same input as the fixture. A provider connection string can omit the password.
        var connection = Environment.GetEnvironmentVariable(
            Phase78APostgreSqlIntegrationFixture.ConnectionEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("The temporary test connection is missing.");
        return new IrlmmoDbContext(new DbContextOptionsBuilder<IrlmmoDbContext>()
            .UseNpgsql(connection, o => o.UseNetTopologySuite())
            .AddInterceptors(interceptor).Options);
    }

    private static CharacterInventoryStateEntity Bag(Guid owner, DateTimeOffset now) => new()
    {
        CharacterId = owner, CapacitySlots = 24, ContentRevision = 1,
        LayoutRevision = 1, UpdatedAt = now, RowVersion = 1
    };

    private static InventoryItemEntity Stack(Guid owner, string definition, int count, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), CharacterId = owner, ItemDefinitionId = definition, Quantity = count,
        ContainerType = "inventory", ContainerSlot = 0, PreferredInventorySlot = 0,
        BindingStatus = "unbound", StackKey = Guid.NewGuid().ToString("N"), InstanceStats = "{}",
        CreatedAt = now, UpdatedAt = now, RowVersion = 1
    };

    private async Task<Guid> SeedQuest()
    {
        var hero = await fixture.SeedEconomyActorAsync();
        var id = hero.CharacterId;
        var now = DateTimeOffset.UtcNow;
        await using var db = fixture.CreateDbContext();
        (await db.Characters.SingleAsync(c => c.Id == id)).CurrentClassId = "mage";
        db.CharacterClasses.Add(new CharacterClassEntity
        {
            Id = Guid.NewGuid(), CharacterId = id, ClassId = "mage", Level = 1,
            Experience = 0, UnlockedAt = now, LastPlayedAt = now
        });
        db.CharacterInventoryStates.Add(Bag(id, now));
        db.InventoryItems.Add(Stack(id, "wild_herb", 7, now));
        await db.SaveChangesAsync();
        await new ObjectiveProgressService(db).GrantObjectiveAsync(id, WorldObjectiveCatalog.HerbalBeginningsKey, now);
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<ObjectiveClaimOutcome> Claim(Guid id, DbTransactionInterceptor? observer = null)
    {
        await using var db = Open(observer);
        return await new ObjectiveClaimService(db, new ObjectiveProgressService(db), TimeProvider.System,
            NullLogger<ObjectiveClaimService>.Instance).ClaimAsync(id, WorldObjectiveCatalog.HerbalBeginningsKey);
    }

    private async Task CheckQuest(Guid id, bool awarded)
    {
        await using var db = fixture.CreateDbContext();
        var items = await db.InventoryItems.Where(x => x.CharacterId == id && x.ContainerType == "inventory").ToListAsync();
        Assert.Equal(awarded ? 2 : 7, items.Where(x => x.ItemDefinitionId == "wild_herb").Sum(x => x.Quantity));
        Assert.Equal(awarded ? 1 : 0, items.Where(x => x.ItemDefinitionId == ProfessionCatalog.BasicSickleItemDefinitionId).Sum(x => x.Quantity));
        Assert.Equal(awarded ? 50L : 0L, (await db.CharacterClasses.SingleAsync(c => c.CharacterId == id && c.ClassId == "mage")).Experience);
        Assert.Equal(awarded ? 1 : 0, await db.CharacterProfessions.CountAsync(p => p.CharacterId == id && p.ProfessionId == ProfessionCatalog.Herbalism));
        var quest = await db.CharacterObjectives.SingleAsync(q => q.CharacterId == id && q.ObjectiveDefinitionKey == WorldObjectiveCatalog.HerbalBeginningsKey);
        Assert.Equal(awarded, quest.Status == "claimed");
    }

    [PostgreSqlIntegrationFact]
    public async Task SimultaneousQuestClaimsGrantOnce()
    {
        var id = await SeedQuest();
        var gate = new Overlap();
        var results = await Task.WhenAll(Claim(id, gate), Claim(id, gate));
        gate.Check();
        Assert.All(results, r => Assert.True(r.Success, r.ResultCode));
        Assert.Single(results, r => !r.IsReplay);
        var retry = await Claim(id);
        Assert.True(retry.Success && retry.IsReplay);
        foreach (var r in results.Append(retry)) Assert.Equal(50, r.Reward!.ClassExperienceAwarded);
        await CheckQuest(id, true);
    }

    [PostgreSqlIntegrationFact]
    public async Task InterruptedQuestCanBeRetried()
    {
        var id = await SeedQuest();
        await Assert.ThrowsAsync<TestInterruption>(() => Claim(id, new StopBeforeCommit()));
        await CheckQuest(id, false);
        var retry = await Claim(id);
        Assert.True(retry.Success && !retry.IsReplay, retry.ResultCode);
        await CheckQuest(id, true);
    }

    private static SerializableEconomyExecutor Executor(IrlmmoDbContext db) =>
        new(db, NullLogger<SerializableEconomyExecutor>.Instance);

    private async Task<InternalAssetTransferCommand> SeedTransfer()
    {
        var from = await fixture.SeedEconomyActorAsync();
        var to = await fixture.SeedEconomyActorAsync();
        var actor = new EconomyActor(from.UserId, from.SessionId, from.CharacterId);
        var now = DateTimeOffset.UtcNow;
        var operation = Guid.NewGuid();
        var action = Guid.NewGuid();
        var name = $"test_herb_{operation:N}";
        await using var db = fixture.CreateDbContext();
        db.ItemDefinitions.Add(new ItemDefinitionEntity
        {
            Id = name, Name = "Trade herb", ItemType = "material", Category = "materials",
            Rarity = "common", StackLimit = 99, BindingRule = "unbound", IsTradeable = true,
            IsEnabled = true, CreatedAt = now, UpdatedAt = now
        });
        foreach (var id in new[] { from.CharacterId, to.CharacterId })
        {
            db.CharacterInventoryStates.Add(Bag(id, now));
            db.CharacterCurrencyBalances.Add(new CharacterCurrencyBalanceEntity
            {
                CharacterId = id, CurrencyType = EconomyPolicy.GoldCurrencyType,
                Balance = id == from.CharacterId ? 100 : 0, RowVersion = 1, UpdatedAt = now
            });
        }
        new EconomyOperationAuthority(db).StageStarted(operation, actor,
            EconomyPolicy.InternalAssetTransferOperationType, action,
            EconomyRequestHasher.Hash(new { operation, state = "reservations_open" }), now);
        await db.SaveChangesAsync();
        var stack = Stack(from.CharacterId, name, 5, now);
        db.InventoryItems.Add(stack);
        await db.SaveChangesAsync();
        var reservation = await new InventoryReservationAuthority(db, new InventoryCapacityAuthority(db),
            new EconomyRowLockService(db), Executor(db), TimeProvider.System)
            .ReserveAsync(new InventoryReservationCommand(operation, stack.Id, from.CharacterId, 2, stack.RowVersion));
        Assert.True(reservation.Success, reservation.ResultCode);
        return new InternalAssetTransferCommand(operation, actor, action, from.CharacterId, "A", to.CharacterId, "B", 3,
            [new InternalItemTransferLine(reservation.ReservationId!.Value, stack.Id, from.CharacterId,
                to.CharacterId, 2, reservation.ItemRowVersion)],
            [new InternalGoldTransferLine(from.CharacterId, to.CharacterId, 10, 1, 1)]);
    }

    private async Task<InternalAssetTransferOutcome> Transfer(InternalAssetTransferCommand request,
        DbTransactionInterceptor? observer = null)
    {
        await using var db = Open(observer);
        return await new InternalAssetTransferService(db, new InventoryCapacityAuthority(db),
            new EconomyOperationAuthority(db), new EconomyRowLockService(db), new GoldTransactionAuthority(db),
            Executor(db), TimeProvider.System).CommitAsync(request);
    }

    private async Task CheckTransfer(InternalAssetTransferCommand request, string reservationStatus, Guid? receiptId)
    {
        await using var db = fixture.CreateDbContext();
        var name = $"test_herb_{request.OperationId:N}";
        var stacks = await db.InventoryItems.Where(i => i.ItemDefinitionId == name).ToListAsync();
        Assert.Equal(5, stacks.Sum(s => s.Quantity));
        foreach (var owner in new[] { request.CharacterAId, request.CharacterBId })
        {
            var a = owner == request.CharacterAId;
            var gold = await db.CharacterCurrencyBalances.SingleAsync(b => b.CharacterId == owner && b.CurrencyType == EconomyPolicy.GoldCurrencyType);
            Assert.Equal(a ? (receiptId.HasValue ? 90L : 100L) : (receiptId.HasValue ? 10L : 0L), gold.Balance);
            Assert.Equal(a ? (receiptId.HasValue ? 3 : 5) : (receiptId.HasValue ? 2 : 0),
                stacks.Where(i => i.CharacterId == owner && i.ContainerType == "inventory").Sum(i => i.Quantity));
        }
        var reservation = await db.InventoryAssetReservations.SingleAsync(r => r.OperationId == request.OperationId);
        Assert.Equal(reservationStatus, reservation.Status);
        var receipts = await db.EconomyReceipts.Where(r => r.OperationId == request.OperationId).ToListAsync();
        if (!receiptId.HasValue) { Assert.Empty(receipts); return; }
        Assert.Equal(receiptId.Value, Assert.Single(receipts).Id);
        Assert.Equal(1, await db.EconomyReceiptCurrencyLines.CountAsync(r => r.ReceiptId == receiptId.Value));
        Assert.Equal(1, await db.EconomyReceiptItemLines.CountAsync(r => r.ReceiptId == receiptId.Value));
    }

    [PostgreSqlIntegrationFact]
    public async Task SimultaneousTransfersShareOneReceipt()
    {
        var request = await SeedTransfer();
        var gate = new Overlap();
        var results = await Task.WhenAll(Transfer(request, gate), Transfer(request, gate));
        gate.Check();
        Assert.All(results, r => Assert.True(r.Success, r.ResultCode));
        var receipt = Assert.Single(results, r => !r.IsReplay).Receipt!.ReceiptId;
        var retry = await Transfer(request);
        Assert.True(retry.IsReplay && retry.Success);
        foreach (var result in results.Append(retry)) Assert.Equal(receipt, result.Receipt!.ReceiptId);
        var changed = await Transfer(request with { Gold = [request.Gold[0] with { Amount = 11 }] });
        Assert.False(changed.Success);
        Assert.Equal("idempotency_key_reused", changed.ResultCode);
        await CheckTransfer(request, EconomyPolicy.ReservationConsumed, receipt);
    }

    [PostgreSqlIntegrationFact]
    public async Task InterruptedTransferCanBeRetried()
    {
        var request = await SeedTransfer();
        await Assert.ThrowsAsync<TestInterruption>(() => Transfer(request, new StopBeforeCommit()));
        await CheckTransfer(request, EconomyPolicy.ReservationActive, null);
        var retry = await Transfer(request);
        Assert.True(retry.Success && !retry.IsReplay, retry.ResultCode);
        await CheckTransfer(request, EconomyPolicy.ReservationConsumed, retry.Receipt!.ReceiptId);
    }

    [PostgreSqlIntegrationFact]
    public async Task InsufficientGoldLeavesBothBagsIntact()
    {
        var request = await SeedTransfer();
        request = request with { Gold = [request.Gold[0] with { Amount = 101 }] };
        var result = await Transfer(request);
        Assert.False(result.Success);
        Assert.Equal("gold_balance_unavailable", result.ResultCode);
        var retry = await Transfer(request);
        Assert.True(!retry.Success && retry.IsReplay);
        Assert.Equal(result.ResultCode, retry.ResultCode);
        await CheckTransfer(request, EconomyPolicy.ReservationReleased, null);
    }
}

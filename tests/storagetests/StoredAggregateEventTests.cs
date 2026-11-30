using System;
using core.Cryptos;
using core.fs.Options;
using core.Routines;
using Newtonsoft.Json;
using storage.shared;
using Xunit;

namespace storagetests
{
    public class StoredAggregateEventTests
    {
        private static readonly DateTimeOffset When = new(2024, 1, 2, 3, 4, 5, TimeSpan.Zero);

        [Fact]
        public void MovedCoreEvent_RoundTrips_AndLoadsFromLegacyAssemblyName()
        {
            var userId = Guid.NewGuid();
            var original = new CryptoPurchased(Guid.NewGuid(), Guid.NewGuid(), When, userId, "BTC", 1.5m, 100m, "notes");

            var json = StoredAggregateEventModule.serializeEvent(original);
            var restored = Assert.IsType<CryptoPurchased>(StoredAggregateEventModule.deserializeEvent(json));

            Assert.Contains("\"$type\":\"core.Cryptos.CryptoPurchased, core.fs\"", json);
            Assert.Equal(original.Id, restored.Id);
            Assert.Equal(original.AggregateId, restored.AggregateId);
            Assert.Equal(original.When, restored.When);
            Assert.Equal(userId, restored.UserId);
            Assert.Equal("BTC", restored.Token);
            Assert.Equal(1.5m, restored.Quantity);
            Assert.Equal(100m, restored.DollarAmountSpent);
            Assert.Equal("notes", restored.Notes);

            // same event as persisted before it moved out of the C# core assembly
            var legacyJson = json.Replace(", core.fs\"", ", core\"");
            var legacy = Assert.IsType<CryptoPurchased>(StoredAggregateEventModule.deserializeEvent(legacyJson));
            Assert.Equal(original.Id, legacy.Id);
            Assert.Equal(100m, legacy.DollarAmountSpent);
        }

        [Fact]
        public void RoutineEventStoredUnderCoreAssembly_Loads()
        {
            // shape of RoutineCreated as persisted when it lived in the C# core assembly
            var id = Guid.NewGuid();
            var aggregateId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var json = "{\"$type\":\"core.Routines.RoutineCreated, core\"," +
                       $"\"Description\":\"desc\",\"Name\":\"name\",\"UserId\":\"{userId}\"," +
                       $"\"Id\":\"{id}\",\"AggregateId\":\"{aggregateId}\",\"When\":\"2024-01-02T03:04:05+00:00\"}}";

            var restored = Assert.IsType<RoutineCreated>(StoredAggregateEventModule.deserializeEvent(json));

            Assert.Equal(id, restored.Id);
            Assert.Equal(aggregateId, restored.AggregateId);
            Assert.Equal(When, restored.When);
            Assert.Equal("name", restored.Name);
            Assert.Equal("desc", restored.Description);
            Assert.Equal(userId, restored.UserId);
        }

        [Fact]
        public void CoreFsEvent_RoundTrips()
        {
            var original = new OptionPositionOpened(Guid.NewGuid(), Guid.NewGuid(), When, "AAPL");

            var json = StoredAggregateEventModule.serializeEvent(original);
            var restored = Assert.IsType<OptionPositionOpened>(StoredAggregateEventModule.deserializeEvent(json));

            Assert.Contains("\"$type\":\"core.fs.Options.OptionPositionOpened, core.fs\"", json);
            Assert.Equal(original.AggregateId, restored.AggregateId);
            Assert.Equal("AAPL", restored.UnderlyingTicker);
        }

        [Fact]
        public void EventRecordedUnderCoreAssembly_ResolvesFromCoreFs()
        {
            // simulates an event persisted while its type lived in the C# core assembly
            // and has since been moved to core.fs with the same namespace
            var original = new OptionPositionOpened(Guid.NewGuid(), Guid.NewGuid(), When, "AAPL");
            var json = StoredAggregateEventModule.serializeEvent(original)
                .Replace("\"$type\":\"core.fs.Options.OptionPositionOpened, core.fs\"",
                         "\"$type\":\"core.fs.Options.OptionPositionOpened, core\"");

            var restored = Assert.IsType<OptionPositionOpened>(StoredAggregateEventModule.deserializeEvent(json));

            Assert.Equal(original.AggregateId, restored.AggregateId);
            Assert.Equal("AAPL", restored.UnderlyingTicker);
        }

        [Fact]
        public void UnknownType_StillFails()
        {
            var json = "{\"$type\":\"core.Nope.DoesNotExist, core\",\"Id\":\"" + Guid.NewGuid() + "\"}";

            Assert.Throws<JsonSerializationException>(() => StoredAggregateEventModule.deserializeEvent(json));
        }
    }
}

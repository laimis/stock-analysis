using System;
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
        public void CoreEvent_RoundTrips()
        {
            var original = new RoutineCreated(Guid.NewGuid(), Guid.NewGuid(), When, "description", "name", Guid.NewGuid());

            var json = StoredAggregateEventModule.serializeEvent(original);
            var restored = Assert.IsType<RoutineCreated>(StoredAggregateEventModule.deserializeEvent(json));

            Assert.Contains("\"$type\":\"core.Routines.RoutineCreated, core\"", json);
            Assert.Equal(original.Id, restored.Id);
            Assert.Equal(original.AggregateId, restored.AggregateId);
            Assert.Equal(original.When, restored.When);
            Assert.Equal(original.Name, restored.Name);
            Assert.Equal(original.Description, restored.Description);
            Assert.Equal(original.UserId, restored.UserId);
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

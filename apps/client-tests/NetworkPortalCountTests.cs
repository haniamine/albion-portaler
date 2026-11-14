using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services.Albion;
using Xunit;

namespace AlbionPortaler.Client.Tests;

public sealed class NetworkPortalCountTests
{
    private static readonly DateTime JoinedAt = new(2026, 11, 1, 14, 13, 44, DateTimeKind.Utc);
    private static readonly MapPacketSignal[] NoSignals = Array.Empty<MapPacketSignal>();
    private static readonly MapPacketSignal[] Joined = { new(MapSignalKind.Joined, "TNL-312", "Tester", JoinedAt) };

    [Fact]
    public void ReaderListsEncryptedEventsButNotPlainOnes()
    {
        var reader = new EncryptedEventReader();

        Assert.Equal(new[] { 98, 114, 34 }, reader.Read(PhotonPacketBuilder.EncryptedEvents(98, 114, 34)));
        Assert.Empty(reader.Read(PhotonPacketBuilder.AlbionEvent(1, (0, 5))));
    }

    [Fact]
    public void ReaderJoinsFragmentsOfAnEncryptedEvent()
    {
        var reader = new EncryptedEventReader();
        var counts = PhotonPacketBuilder.FragmentedEncryptedEvent(306, 120, startSequence: 40)
            .Select(packet => reader.Read(packet))
            .ToList();

        Assert.Equal(new[] { 0, 0, 1 }, counts.Select(lengths => lengths.Count));
        Assert.Equal(306, counts[^1].Single());
    }

    [Fact]
    public void CounterCountsTheBurstAfterAJoin()
    {
        var counter = new PortalBurstCounter();

        // Leaving the previous map: not part of the new map's burst.
        Assert.Null(counter.Observe(PhotonPacketBuilder.EncryptedEvents(114, 98), JoinedAt.AddSeconds(-3), NoSignals));

        Assert.Null(counter.Observe(PhotonPacketBuilder.EncryptedEvents(34, 34, 82), JoinedAt, Joined));
        Assert.Null(counter.Observe(PhotonPacketBuilder.EncryptedEvents(114, 114, 98), JoinedAt.AddMilliseconds(5), NoSignals));
        Assert.Null(counter.Observe(PhotonPacketBuilder.EncryptedEvents(114, 98), JoinedAt.AddMilliseconds(400), NoSignals));

        // Later updates of the map (98-byte events while staying) close the window uncounted.
        var burst = counter.Observe(PhotonPacketBuilder.EncryptedEvents(98), JoinedAt.AddSeconds(5), NoSignals);

        Assert.Equal(new PortalBurst("TNL-312", 5, JoinedAt), burst);
    }
}

using System;
using Common.Messaging;
#if COOP_API
using Coop.Api.Messaging;
#endif
using ProtoBuf;

namespace CoodszCoopCompat;

// The two messages of the recruitment sync. Field numbers and names are the wire format, so
// they never change. The tests send both through the serializer.
[ProtoContract]
public sealed class GarrisonRecruitmentOrder : ICommand
{
    [ProtoMember(1)] public string TownId { get; set; } = "";
    // Zero requests the current settings. Positive field IDs are stable on the wire.
    [ProtoMember(2)] public int Field { get; set; }
    [ProtoMember(3)] public int Expected { get; set; }
    [ProtoMember(4)] public int Value { get; set; }
    [ProtoMember(5)] public int Sequence { get; set; }
}

[ProtoContract]
public sealed class GarrisonRecruitmentState : ICommand
{
    [ProtoMember(1)] public string TownId { get; set; } = "";
    [ProtoMember(2)] public int[] Values { get; set; } = Array.Empty<int>();
    [ProtoMember(3)] public int Sequence { get; set; }
}

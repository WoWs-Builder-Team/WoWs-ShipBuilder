using System.Collections.Immutable;
using FluentAssertions;
using WoWsShipBuilder.DataStructures.Modifiers;
using WoWsShipBuilder.Features.DataContainers;

namespace WoWsShipBuilder.Test.Features.DataContainers;

[TestFixture]
public class ApplyModifiers
{
    private const string Property = "TestDataContainer.Value";

    [Test]
    public void ApplyModifiers_UnassignedProcessingKind_IgnoresModifier()
    {
        var modifiers = ImmutableList.Create(CreateModifier(ValueProcessingKind.NotAssigned), CreateModifier(ValueProcessingKind.RawAdd));

        modifiers.ApplyModifiers(Property, 10M).Should().Be(12M);
        modifiers.ApplyModifiers(Property, 10).Should().Be(12);
        modifiers.ToList().ApplyModifiers(Property, 10M).Should().Be(12M);
        modifiers.ToList().ApplyModifiers(Property, 10).Should().Be(12);
    }

    private static Modifier CreateModifier(ValueProcessingKind processingKind)
    {
        return new("test", 2, null, null, Unit.None, ImmutableHashSet.Create(Property), DisplayValueProcessingKind.Raw, processingKind);
    }
}

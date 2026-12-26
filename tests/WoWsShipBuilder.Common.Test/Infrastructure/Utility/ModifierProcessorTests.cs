using System.Collections.Immutable;
using FluentAssertions;
using Moq;
using WoWsShipBuilder.DataStructures.Modifiers;
using WoWsShipBuilder.Infrastructure.Localization;
using WoWsShipBuilder.Infrastructure.Utility;

namespace WoWsShipBuilder.Test.Infrastructure.Utility;

[TestFixture]
public class ModifierProcessorTests
{
    private const string ModifierName = "newModifier";

    [TestCase(ReturnFilter.All, "2 newModifier")]
    [TestCase(ReturnFilter.Description, "newModifier")]
    [TestCase(ReturnFilter.Value, "2")]
    public void GetUiModifierString_ModifierWithoutMetadata_ReturnsRawNameAndValue(ReturnFilter filter, string expected)
    {
        var modifier = new Modifier(ModifierName, 2, string.Empty, null);

        ModifierProcessor.GetUiModifierString(modifier, filter, CreateLocalizer()).Should().Be(expected);
    }

    [Test]
    public void GetUiModifierString_UnassignedProcessingWithLocalizationKey_ReturnsLocalizedDescription()
    {
        var modifier = CreateModifier("KEY", Unit.NotAssigned, DisplayValueProcessingKind.NotAssigned);

        ModifierProcessor.GetUiModifierString(modifier, ReturnFilter.All, CreateLocalizer()).Should().Be("2 localized KEY");
    }

    [Test]
    public void GetUiModifierString_OnlyUnitUnassigned_ReturnsProcessedValueWithoutUnit()
    {
        var modifier = CreateModifier("KEY", Unit.NotAssigned, DisplayValueProcessingKind.ToPositive);

        ModifierProcessor.GetUiModifierString(modifier, ReturnFilter.Value, CreateLocalizer()).Should().Be("+2");
    }

    /// <summary>
    /// Modifiers that are known but intentionally have no text must stay hidden.
    /// </summary>
    [Test]
    public void GetUiModifierString_AssignedModifierWithoutLocalization_ReturnsEmptyString()
    {
        var modifier = CreateModifier(string.Empty, Unit.None, DisplayValueProcessingKind.Raw);

        ModifierProcessor.GetUiModifierString(modifier, ReturnFilter.All, CreateLocalizer()).Should().BeEmpty();
    }

    private static Modifier CreateModifier(string gameLocalizationKey, Unit unit, DisplayValueProcessingKind displayKind)
    {
        return new(ModifierName, 2, gameLocalizationKey, null, unit, ImmutableHashSet<string>.Empty, displayKind, ValueProcessingKind.None);
    }

    private static ILocalizer CreateLocalizer()
    {
        var localizer = new Mock<ILocalizer>();
        localizer.Setup(x => x.GetGameLocalization(It.IsAny<string>())).Returns((string key) => new(true, $"localized {key}"));
        return localizer.Object;
    }
}

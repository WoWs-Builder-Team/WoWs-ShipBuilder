using System.Collections.Immutable;
using FluentAssertions;
using WoWsShipBuilder.DataStructures;
using WoWsShipBuilder.DataStructures.Captain;
using WoWsShipBuilder.Features.ShipStats.ViewModels;

namespace WoWsShipBuilder.Test.Features.ShipStats.CaptainSkillSelectorViewModelTests;

/// <summary>
/// Game updates can remove skills or make them unavailable for a ship class, but builds referencing them stay in circulation.
/// </summary>
[TestFixture]
public class LoadBuild
{
    private const int CruiserSkill = 1;

    private const int SecondCruiserSkill = 2;

    private const int DestroyerSkill = 3;

    private const int UnknownSkill = 999;

    [Test]
    public void LoadBuild_AllSkillsAvailable_LoadsAllSkills()
    {
        var vm = CreateViewModel();

        vm.LoadBuild([CruiserSkill, SecondCruiserSkill], null);

        vm.GetSkillNumberList().Should().Equal(CruiserSkill, SecondCruiserSkill);
        vm.AssignedPoints.Should().Be(3);
        vm.UnavailableSkillNumbers.Should().BeEmpty();
    }

    [TestCase(UnknownSkill)]
    [TestCase(DestroyerSkill)]
    public void LoadBuild_UnavailableSkill_LoadsRemainingSkills(int unavailableSkill)
    {
        var vm = CreateViewModel();

        vm.LoadBuild([CruiserSkill, unavailableSkill, SecondCruiserSkill], null);

        vm.GetSkillNumberList().Should().Equal(CruiserSkill, SecondCruiserSkill);
        vm.AssignedPoints.Should().Be(3);
        vm.UnavailableSkillNumbers.Should().Equal(unavailableSkill);
    }

    private static CaptainSkillSelectorViewModel CreateViewModel()
    {
        var captain = new Captain
        {
            Id = 1,
            Index = "PTW001",
            Name = "PTW001_Test",
            Nation = Nation.Usa,
            Skills = new Dictionary<string, Skill>
            {
                ["First"] = CreateSkill(CruiserSkill, ShipClass.Cruiser, 0),
                ["Second"] = CreateSkill(SecondCruiserSkill, ShipClass.Cruiser, 1),
                ["Third"] = CreateSkill(DestroyerSkill, ShipClass.Destroyer, 0),
            }.ToImmutableDictionary(),
        };

        return new(ShipClass.Cruiser, (captain, null));
    }

    private static Skill CreateSkill(int number, ShipClass shipClass, int tier) => new()
    {
        SkillNumber = number,
        LearnableOn = [shipClass],
        Tiers = [new(tier, 0, shipClass)],
    };
}

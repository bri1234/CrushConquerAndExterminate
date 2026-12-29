/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

namespace GameCoreLib.Production;

/// <summary>Maps production definitions to their English display names.</summary>
internal static class ProductionDefinitionDisplayNames
{
    /// <summary>Gets the display name of one producible definition.</summary>
    /// <param name="definitionId">The stable entity-definition identifier.</param>
    /// <returns>The matching display name.</returns>
    internal static string Get(int definitionId) => definitionId switch
    {
        6 => "Machine Gunner",
        7 => "Berzerker",
        8 => "Seeder",
        9 => "Grenadier",
        10 => "Rioter",
        11 => "Pod Launcher",
        12 => "Flamer",
        13 => "Pyromaniac",
        14 => "Weed Killer",
        15 => "Rocketeer",
        16 => "Bonebreaker",
        17 => "Spore Missile",
        18 => "Laser Rifleman",
        19 => "Spirit Archer",
        20 => "Steriliser",
        21 => "Technician",
        22 => "Tinkerer",
        23 => "Repair Drone",
        24 => "Kamikaze",
        25 => "Martyr",
        26 => "Detonator",
        42 => "Mobile Outpost",
        43 => "Mobile Clan Hall",
        44 => "Mobile Barn",
        45 => "Mobile Drill Rig",
        46 => "Mobile Derrick",
        47 => "Mobile Oilbot",
        48 => "Oil Tanker",
        49 => "Bull Ant Tanker",
        50 => "Oil Hauler",
        51 => "Dirt Bike",
        52 => "Hover Buggy",
        53 => "ATV",
        54 => "Viper Tank",
        55 => "Barrage Craft",
        56 => "Ironclad",
        57 => "Behemoth",
        58 => "Dire Wolf",
        59 => "Pit Scorpion",
        60 => "Crinoid",
        61 => "War Mastodon",
        62 => "War Hippo",
        63 => "Missile Crab",
        64 => "Mega Beetle",
        65 => "Patrolbot",
        66 => "Interceptor",
        67 => "Radiator",
        68 => "Tankbot",
        69 => "Plasma Fortress",
        70 => "Arc Strider",
        71 => "Grim Reaper",
        72 => "Outpost",
        73 => "Clan Hall",
        74 => "Barn",
        75 => "Barracks",
        76 => "Warrior Hall",
        77 => "Microunit Factory",
        78 => "Machine Shop",
        79 => "Beast Enclosure",
        80 => "Macrounit Factory",
        81 => "Armoury",
        82 => "Forge",
        83 => "Weapon Control",
        84 => "Power Station",
        85 => "Power Plant",
        86 => "Power Unit",
        90 => "Thermal Exchanger",
        91 => "Pig Pen",
        92 => "Wind Turbine",
        93 => "Solar Collector",
        94 => "Big Pig",
        95 => "Windmill",
        96 => "Repair Bay",
        97 => "Healing Tent",
        98 => "Maintenance Depot",
        99 => "Research Lab",
        100 => "Alchemy Hall",
        101 => "Logic Core",
        102 => "Blood Altar",
        103 => "Sentry Gun",
        104 => "Bone Crusher",
        105 => "Seed Turret",
        106 => "Cannon Tower",
        107 => "The Worm",
        108 => "Pod Cannon",
        109 => "Anti-Aircraft Tower",
        110 => "Bazooka Battery",
        111 => "Solar Intensifier",
        112 => "Laser Destroyer",
        113 => "Soul Eater",
        114 => "Lightning Generator",
        115 => "Barricade",
        116 => "Skeletal Wall",
        117 => "Boundary Fence",
        118 => "Force Wall",
        119 => "Thunder Fence",
        120 => "Bugzapper",
        124 => "Falcon",
        125 => "Pteranodon",
        126 => "Sky Hunter",
        127 => "Condor",
        128 => "Wasp Bomber",
        129 => "Crop Duster Bomber",
        130 => "Airlifter",
        131 => "Floater",
        132 => "Transport Dome",
        133 or 134 or 135 => "Small",
        136 or 137 or 138 => "Medium",
        139 or 140 or 141 => "Large",
        _ => throw new ArgumentOutOfRangeException(
            nameof(definitionId),
            definitionId,
            "No production display name is defined for the identifier."),
    };
}

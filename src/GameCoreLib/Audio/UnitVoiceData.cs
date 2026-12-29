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


namespace GameCoreLib.Audio;

/// <summary>
/// Contains the spoken responses of every entity definition that answers the player.
/// </summary>
internal static class UnitVoiceData
{
    /// <summary>Creates the voice profiles of all speaking definitions.</summary>
    /// <returns>The profiles ordered by their stable definition identifier.</returns>
    internal static UnitVoiceProfile[] Create() =>
    [
        //   6  Machine Gunner
        new(6, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //   7  Berzerker
        new(7, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [54, 55, 56, 57], entityOrderVeteran: [69, 70, 71]),
        //   8  Seeder
        new(8, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //   9  Grenadier
        new(9, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  10  Rioter
        new(10, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [54, 55, 56, 57], entityOrderVeteran: [69, 70, 71]),
        //  11  Pod Launcher
        new(11, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  12  Flamer
        new(12, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  13  Pyromaniac
        new(13, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [54, 55, 56, 57], entityOrderVeteran: [69, 70, 71]),
        //  14  Weed Killer
        new(14, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  15  Rocketeer
        new(15, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  16  Bonebreaker
        new(16, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [54, 55, 56, 57], entityOrderVeteran: [69, 70, 71]),
        //  17  Spore Missile
        new(17, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  18  Laser Rifleman
        new(18, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  19  Spirit Archer
        new(19, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [54, 55, 56, 57], entityOrderVeteran: [69, 70, 71]),
        //  20  Steriliser
        new(20, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  21  Technician
        new(21, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  22  Tinkerer
        new(22, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [54, 55, 56, 57], entityOrderVeteran: [69, 70, 71]),
        //  23  Repair Drone
        new(23, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  24  Kamikaze
        new(24, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  25  Martyr
        new(25, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [54, 55, 56, 57], entityOrderVeteran: [69, 70, 71]),
        //  26  Detonator
        new(26, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  27  Scourge Demon
        new(27, selectionRookie: [181], selectionVeteran: [181],
            orderRookie: [182], orderVeteran: [182],
            entityOrderRookie: [181], entityOrderVeteran: [181]),
        //  28  Prisoner
        new(28, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  29  Prisoner of War
        new(29, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [54, 55, 56, 57], entityOrderVeteran: [69, 70, 71]),
        //  42  Mobile Outpost
        new(42, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [], entityOrderVeteran: []),
        //  43  Mobile Clan Hall
        new(43, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [], entityOrderVeteran: []),
        //  44  Mobile Barn
        new(44, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [], entityOrderVeteran: []),
        //  45  Mobile Drill Rig
        new(45, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [], entityOrderVeteran: []),
        //  46  Mobile Derrick
        new(46, selectionRookie: [65, 66, 67, 68], selectionVeteran: [77, 78, 79, 80],
            orderRookie: [60, 61, 62, 63], orderVeteran: [73, 74, 75, 76],
            entityOrderRookie: [], entityOrderVeteran: []),
        //  47  Mobile Oilbot
        new(47, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [], entityOrderVeteran: []),
        //  48  Oil Tanker
        new(48, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  49  Bull Ant Tanker
        new(49, selectionRookie: [131], selectionVeteran: [131],
            orderRookie: [132], orderVeteran: [132],
            entityOrderRookie: [132], entityOrderVeteran: [132]),
        //  50  Oil Hauler
        new(50, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  51  Dirt Bike
        new(51, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  52  Hover Buggy
        new(52, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  53  ATV
        new(53, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  54  Viper Tank
        new(54, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  55  Barrage Craft
        new(55, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  56  Ironclad
        new(56, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  57  Behemoth
        new(57, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        //  58  Dire Wolf
        new(58, selectionRookie: [126], selectionVeteran: [126],
            orderRookie: [125], orderVeteran: [125],
            entityOrderRookie: [125], entityOrderVeteran: [125]),
        //  59  Pit Scorpion
        new(59, selectionRookie: [131], selectionVeteran: [131],
            orderRookie: [132], orderVeteran: [132],
            entityOrderRookie: [132], entityOrderVeteran: [132]),
        //  60  Crinoid
        new(60, selectionRookie: [131], selectionVeteran: [131],
            orderRookie: [132], orderVeteran: [132],
            entityOrderRookie: [132], entityOrderVeteran: [132]),
        //  61  War Mastodon
        new(61, selectionRookie: [124], selectionVeteran: [124],
            orderRookie: [123], orderVeteran: [123],
            entityOrderRookie: [123], entityOrderVeteran: [123]),
        //  62  War Hippo
        new(62, selectionRookie: [126], selectionVeteran: [126],
            orderRookie: [125], orderVeteran: [125],
            entityOrderRookie: [125], entityOrderVeteran: [125]),
        //  63  Missile Crab
        new(63, selectionRookie: [129], selectionVeteran: [129],
            orderRookie: [130], orderVeteran: [130],
            entityOrderRookie: [130], entityOrderVeteran: [130]),
        //  64  Mega Beetle
        new(64, selectionRookie: [127], selectionVeteran: [127],
            orderRookie: [128], orderVeteran: [128],
            entityOrderRookie: [128], entityOrderVeteran: [128]),
        //  65  Patrolbot
        new(65, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  66  Interceptor
        new(66, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  67  Radiator
        new(67, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  68  Tankbot
        new(68, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  69  Plasma Fortress
        new(69, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  70  Arc Strider
        new(70, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        //  71  Grim Reaper
        new(71, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        // 124  Falcon
        new(124, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        // 125  Pteranodon
        new(125, selectionRookie: [131], selectionVeteran: [131],
            orderRookie: [132], orderVeteran: [132],
            entityOrderRookie: [132], entityOrderVeteran: [132]),
        // 126  Sky Hunter
        new(126, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        // 127  Condor
        new(127, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        // 128  Wasp Bomber
        new(128, selectionRookie: [129], selectionVeteran: [129],
            orderRookie: [130], orderVeteran: [130],
            entityOrderRookie: [130], entityOrderVeteran: [130]),
        // 129  Crop Duster Bomber
        new(129, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        // 130  Airlifter
        new(130, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        // 131  Floater
        new(131, selectionRookie: [127], selectionVeteran: [127],
            orderRookie: [128], orderVeteran: [128],
            entityOrderRookie: [128], entityOrderVeteran: [128]),
        // 132  Transport Dome
        new(132, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        // 133  Small
        new(133, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        // 134  Small
        new(134, selectionRookie: [126], selectionVeteran: [126],
            orderRookie: [125], orderVeteran: [125],
            entityOrderRookie: [125], entityOrderVeteran: [125]),
        // 135  Small
        new(135, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        // 136  Medium
        new(136, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        // 137  Medium
        new(137, selectionRookie: [131], selectionVeteran: [131],
            orderRookie: [132], orderVeteran: [132],
            entityOrderRookie: [132], entityOrderVeteran: [132]),
        // 138  Medium
        new(138, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        // 139  Large
        new(139, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        // 140  Large
        new(140, selectionRookie: [127], selectionVeteran: [127],
            orderRookie: [128], orderVeteran: [128],
            entityOrderRookie: [128], entityOrderVeteran: [128]),
        // 141  Large
        new(141, selectionRookie: [106, 107, 108, 109], selectionVeteran: [118, 119, 120, 121],
            orderRookie: [101, 102, 103, 104], orderVeteran: [114, 115, 116, 117],
            entityOrderRookie: [95, 96, 97, 98], entityOrderVeteran: [110, 111, 112]),
        // 147  Orion X
        new(147, selectionRookie: [140, 141], selectionVeteran: [140, 141],
            orderRookie: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145], orderVeteran: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145],
            entityOrderRookie: [138, 139, 144], entityOrderVeteran: [138, 139, 144]),
        // 148  Colossus
        new(148, selectionRookie: [140, 141], selectionVeteran: [140, 141],
            orderRookie: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145], orderVeteran: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145],
            entityOrderRookie: [138, 139, 144], entityOrderVeteran: [138, 139, 144]),
        // 149  Mechanoid
        new(149, selectionRookie: [140, 141], selectionVeteran: [140, 141],
            orderRookie: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145], orderVeteran: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145],
            entityOrderRookie: [138, 139, 144], entityOrderVeteran: [138, 139, 144]),
        // 150  Guard Droid
        new(150, selectionRookie: [140, 141], selectionVeteran: [140, 141],
            orderRookie: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145], orderVeteran: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145],
            entityOrderRookie: [138, 139, 144], entityOrderVeteran: [138, 139, 144]),
        // 154  Plasma Tank
        new(154, selectionRookie: [140, 141], selectionVeteran: [140, 141],
            orderRookie: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145], orderVeteran: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145],
            entityOrderRookie: [138, 139, 144], entityOrderVeteran: [138, 139, 144]),
        // 155  Sky Ferry
        new(155, selectionRookie: [140, 141], selectionVeteran: [140, 141],
            orderRookie: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145], orderVeteran: [141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 141, 142, 143, 145],
            entityOrderRookie: [138, 139, 144], entityOrderVeteran: [138, 139, 144]),
        // 156  Cow
        new(156, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        // 157  Cow
        new(157, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
        // 158  Cow
        new(158, selectionRookie: [24, 25, 26, 27], selectionVeteran: [36, 37, 38, 39],
            orderRookie: [19, 20, 21, 22], orderVeteran: [32, 33, 34, 35],
            entityOrderRookie: [13, 14, 15, 16], entityOrderVeteran: [28, 29, 30]),
    ];
}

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

using GameCoreLib.SpriteFiles;
using static GameCoreLib.SpriteFiles.GameSpriteDirectionalAnimationState;

namespace GameAssetConversionLib;

/// <summary>
/// Provides the directional animation indices required by the runtime archive.
/// The table below lists one row per object definition; every row names its sprite
/// identifiers and the animation indices of each state, ordered clockwise from north.
/// </summary>
internal static class GameSpriteDirectionalAnimationData
{
    private static readonly DefinitionData[] Definitions =
    [
        Single(
            6,
            212,
            Bank(Attack, 8, 9, 10, 11, 12, 13, 14, 15),
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(Idle, 16, 17, 19, 22, 21, 23, 20, 18)),
        Single(
            7,
            60,
            Bank(Attack, 15, 14, 12, 10, 8, 9, 11, 13),
            Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
            Bank(Idle, 23, 22, 20, 18, 16, 17, 19, 21)),
        Single(
            8,
            138,
            Bank(Attack, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(Move, 8, 9, 11, 13, 15, 14, 12, 10),
            Bank(Idle, 0, 1, 3, 5, 7, 6, 4, 2)),
        Single(
            9,
            211,
            Bank(Attack, 8, 9, 10, 11, 12, 13, 14, 15),
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(Idle, 16, 17, 19, 23, 21, 22, 20, 18)),
        Single(
            10,
            59,
            Bank(Attack, 15, 14, 12, 10, 8, 9, 11, 13),
            Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
            Bank(Idle, 23, 22, 20, 18, 16, 17, 19, 21)),
        Single(
            11,
            137,
            Bank(Attack, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(Move, 8, 9, 11, 13, 15, 14, 12, 10),
            Bank(Idle, 0, 1, 3, 5, 7, 6, 4, 2)),
        Single(
            12,
            210,
            Bank(Attack, 16, 17, 18, 19, 20, 21, 22, 23),
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(Idle, 8, 9, 10, 11, 12, 13, 14, 15)),
        Single(
            13,
            58,
            Bank(Attack, 15, 14, 12, 10, 8, 9, 11, 13),
            Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
            Bank(Idle, 24, 23, 21, 19, 17, 18, 20, 22)),
        Single(
            14,
            136,
            Bank(Attack, 24, 25, 27, 29, 31, 30, 28, 26),
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(Idle, 0, 2, 6, 10, 14, 12, 8, 4)),
        Single(
            15,
            214,
            Bank(Attack, 8, 9, 10, 11, 12, 13, 14, 15),
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(Idle, 16, 23, 22, 21, 20, 19, 18, 17)),
        Single(
            16,
            62,
            Bank(Attack, 23, 22, 20, 18, 16, 17, 19, 21),
            Bank(Move, 8, 10, 12, 14, 15, 13, 11, 9),
            Bank(Idle, 0, 2, 4, 6, 7, 5, 3, 1)),
        Single(
            17,
            140,
            Bank(Attack, 24, 25, 27, 29, 31, 30, 28, 26),
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(Idle, 0, 2, 6, 10, 14, 12, 8, 4)),
        Single(
            18,
            215,
            Bank(Attack, 8, 9, 11, 12, 14, 15, 17, 18, 20, 19, 21, 16, 22, 13, 23, 10),
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(Idle, 24, 27, 26, 31, 30, 29, 28, 25)),
        Single(
            19,
            63,
            Bank(Attack, 15, 14, 12, 10, 8, 9, 11, 13),
            Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
            Bank(Idle, 23, 22, 20, 18, 16, 17, 19, 21)),
        Single(
            20,
            141,
            Bank(Attack, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(Move, 8, 9, 11, 13, 15, 14, 12, 10),
            Bank(Idle, 0, 1, 3, 5, 7, 6, 4, 2)),
        Single(
            21,
            216,
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(Idle, 8, 9, 10, 11, 12, 13, 14, 15)),
        Single(
            22,
            64,
            Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
            Bank(Idle, 15, 14, 12, 10, 8, 9, 11, 13)),
        Single(
            23,
            142,
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(Idle, 0, 2, 6, 10, 14, 12, 8, 4)),
        Single(
            24,
            213,
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(Idle, 8, 9, 10, 11, 12, 13, 14, 15)),
        Single(
            25,
            61,
            Bank(Attack, 15, 14, 12, 10, 8, 9, 11, 13),
            Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
            Bank(Idle, 23, 22, 20, 18, 16, 17, 19, 21)),
        Single(
            26,
            139,
            Bank(Move, 8, 9, 11, 13, 15, 14, 12, 10),
            Bank(Idle, 0, 1, 3, 5, 7, 6, 4, 2)),
        Single(
            27,
            55,
            Bank(Attack, 15, 14, 12, 10, 8, 9, 11, 13),
            Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
            Bank(Idle, 24, 23, 21, 19, 17, 18, 20, 22)),
        Single(
            28,
            216,
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(Idle, 8, 9, 10, 11, 12, 13, 14, 15)),
        Single(
            29,
            64,
            Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
            Bank(Idle, 15, 14, 12, 10, 8, 9, 11, 13)),
        Single(
            42,
            237,
            Bank(Move, 16, 17, 18, 19, 20, 21, 22, 23),
            Bank(IdleOrTurn, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)),
        Single(
            43,
            84,
            Bank(Move, 23, 22, 20, 18, 16, 17, 19, 21),
            Bank(IdleOrTurn, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13)),
        Single(
            44,
            160,
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(IdleOrTurn, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)),
        Single(
            45,
            236,
            Bank(Move, 16, 17, 18, 19, 20, 21, 22, 23),
            Bank(IdleOrTurn, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)),
        Single(
            46,
            83,
            Bank(Move, 23, 22, 20, 18, 16, 17, 19, 21),
            Bank(IdleOrTurn, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13)),
        Single(
            47,
            159,
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(IdleOrTurn, 0, 1, 2, 3, 6, 7, 10, 11, 14, 15, 12, 13, 8, 9, 4, 5)),
        Single(
            48,
            241,
            Bank(Move, 16, 18, 20, 22, 24, 26, 28, 30),
            Bank(IdleOrTurn, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)),
        Single(
            49,
            88,
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
        Single(
            50,
            166,
            Bank(Move, 16, 19, 23, 27, 31, 28, 24, 20),
            Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
        Single(
            51,
            230,
            Bank(Attack, 8, 9, 10, 11, 12, 13, 14, 15),
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(IdleOrTurn, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31)),
        Dual(
            52,
            Layer(
                226,
                Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
                Bank(IdleOrTurn, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23)),
            Layer(
                239,
                Bank(Normal, 0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1),
                Bank(Fire, 16, 18, 20, 22, 24, 26, 28, 30, 31, 29, 27, 25, 23, 21, 19, 17))),
        Dual(
            53,
            Layer(
                228,
                Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
                Bank(IdleOrTurn, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23)),
            Layer(
                242,
                Bank(Normal, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15),
                Bank(Fire, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31))),
        Dual(
            54,
            Layer(
                227,
                Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
                Bank(IdleOrTurn, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23)),
            Layer(
                240,
                Bank(Normal, 16, 18, 20, 22, 24, 26, 28, 30, 31, 29, 27, 25, 23, 21, 19, 17),
                Bank(Fire, 0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1))),
        Dual(
            55,
            Layer(
                225,
                Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
                Bank(IdleOrTurn, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23)),
            Layer(
                238,
                Bank(Normal, 16, 18, 20, 22, 24, 26, 28, 30, 31, 29, 27, 25, 23, 21, 19, 17),
                Bank(Fire, 0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1))),
        Dual(
            56,
            Layer(
                229,
                Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
                Bank(IdleOrTurn, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23)),
            Layer(
                243,
                Bank(Normal, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15),
                Bank(Fire, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31))),
        Dual(
            57,
            Layer(
                235,
                Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
                Bank(IdleOrTurn, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23)),
            Layer(
                248,
                Bank(Normal, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Single(
            58,
            76,
            Bank(Attack, 31, 30, 28, 26, 24, 25, 27, 29),
            Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
            Bank(IdleOrTurn, 21, 23, 20, 18, 16, 14, 12, 10, 8, 9, 11, 13, 15, 17, 19, 22)),
        Single(
            59,
            85,
            Bank(Attack, 24, 25, 27, 29, 31, 30, 28, 26),
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
        Dual(
            60,
            Layer(
                73,
                Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
                Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
            Layer(
                86,
                Bank(Normal, 31, 30, 28, 26, 24, 22, 20, 18, 16, 17, 19, 21, 23, 25, 27, 29),
                Bank(Fire, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13))),
        Dual(
            61,
            Layer(
                81,
                Bank(Move, 23, 22, 20, 18, 16, 17, 19, 21),
                Bank(IdleOrTurn, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13)),
            Layer(
                93,
                Bank(Normal, 31, 30, 28, 26, 24, 22, 20, 18, 16, 17, 19, 21, 23, 25, 27, 29),
                Bank(Fire, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13))),
        Dual(
            62,
            Layer(
                74,
                Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
                Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
            Layer(
                87,
                Bank(Normal, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18),
                Bank(Fire, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2))),
        Dual(
            63,
            Layer(
                82,
                Bank(Move, 16, 18, 20, 22, 23, 21, 19, 17),
                Bank(IdleOrTurn, 0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1)),
            Layer(
                94,
                Bank(Normal, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18),
                Bank(Fire, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2))),
        Single(
            64,
            75,
            Bank(Attack, 31, 30, 28, 26, 24, 25, 27, 29),
            Bank(Move, 23, 22, 20, 18, 16, 17, 19, 21),
            Bank(IdleOrTurn, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13)),
        Single(
            65,
            161,
            Bank(Attack, 24, 25, 27, 29, 31, 30, 28, 26),
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(IdleOrTurn, 0, 1, 2, 5, 6, 9, 10, 13, 14, 15, 11, 12, 7, 8, 3, 4)),
        Dual(
            66,
            Layer(
                163,
                Bank(Move, 16, 17, 18, 19, 20, 21, 22, 23),
                Bank(IdleOrTurn, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)),
            Layer(
                174,
                Bank(Normal, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Dual(
            67,
            Layer(
                153,
                Bank(Move, 16, 17, 18, 19, 20, 21, 22, 23),
                Bank(IdleOrTurn, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)),
            Layer(
                167,
                Bank(Normal, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15),
                Bank(Fire, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31))),
        Dual(
            68,
            Layer(
                165,
                Bank(Move, 16, 19, 23, 27, 31, 28, 24, 20),
                Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
            Layer(
                175,
                Bank(Normal, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Dual(
            69,
            Layer(
                152,
                Bank(Move, 16, 18, 20, 22, 24, 26, 28, 30),
                Bank(IdleOrTurn, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)),
            Layer(
                164,
                Bank(Normal, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Dual(
            70,
            Layer(
                154,
                Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
                Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
            Layer(
                168,
                Bank(Normal, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Dual(
            71,
            Layer(
                162,
                Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
                Bank(IdleOrTurn, 0, 1, 2, 3, 6, 7, 10, 11, 14, 15, 12, 13, 8, 9, 4, 5)),
            Layer(
                173,
                Bank(Normal, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Dual(
            103,
            Layer(217),
            Layer(
                218,
                Bank(Normal, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18),
                Bank(Fire, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2))),
        Dual(
            104,
            Layer(65),
            Layer(
                66,
                Bank(Normal, 31, 30, 28, 26, 24, 22, 20, 18, 16, 17, 19, 21, 23, 25, 27, 29),
                Bank(Fire, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13))),
        Dual(
            105,
            Layer(144),
            Layer(
                145,
                Bank(Normal, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Dual(
            106,
            Layer(219),
            Layer(
                220,
                Bank(Normal, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18),
                Bank(Fire, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2))),
        Dual(
            107,
            Layer(67),
            Layer(
                68,
                Bank(Normal, 31, 30, 28, 26, 24, 22, 20, 18, 16, 17, 19, 21, 23, 25, 27, 29),
                Bank(Fire, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13))),
        Dual(
            108,
            Layer(146),
            Layer(
                147,
                Bank(Normal, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Dual(
            109,
            Layer(221),
            Layer(
                222,
                Bank(Normal, 16, 18, 20, 22, 24, 26, 28, 30, 31, 29, 27, 25, 23, 21, 19, 17),
                Bank(Fire, 0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1))),
        Dual(
            110,
            Layer(69),
            Layer(
                70,
                Bank(Normal, 31, 30, 28, 26, 24, 22, 20, 18, 16, 17, 19, 21, 23, 25, 27, 29),
                Bank(Fire, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13))),
        Dual(
            111,
            Layer(148),
            Layer(
                149,
                Bank(Normal, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Dual(
            112,
            Layer(223),
            Layer(
                224,
                Bank(Normal, 16, 18, 20, 22, 24, 26, 28, 30, 31, 29, 27, 25, 23, 21, 19, 17),
                Bank(Fire, 0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1))),
        Dual(
            113,
            Layer(71),
            Layer(
                72,
                Bank(Normal, 31, 30, 28, 26, 24, 22, 20, 18, 16, 17, 19, 21, 23, 25, 27, 29),
                Bank(Fire, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13))),
        Dual(
            114,
            Layer(150),
            Layer(
                151,
                Bank(Normal, 8, 7, 6, 5, 4, 3, 2, 1, 0, 15, 14, 13, 12, 11, 10, 9),
                Bank(Fire, 24, 23, 22, 21, 20, 19, 18, 17, 16, 31, 30, 29, 28, 27, 26, 25))),
        Single(
            124,
            180,
            Bank(Attack, 3, 10, 18, 26, 34, 42, 52, 62, 67, 63, 53, 43, 35, 27, 19, 11),
            Bank(Flight, 0, 4, 12, 20, 28, 36, 44, 56, 64, 57, 45, 37, 29, 21, 13, 5),
            Bank(
                Parked,
                null, null, null, null, null, null, 46, null, null, null, 47, null, null, null,
                null, null),
            Bank(TurnLeft, 1, 6, 14, 22, 30, 38, 48, 58, 65, 61, 51, 41, 33, 24, 17, 9),
            Bank(TurnRight, 2, 8, 16, 25, 32, 40, 50, 60, 66, 59, 49, 39, 31, 23, 15, 7),
            Bank(
                Takeoff,
                null, null, null, null, null, null, 54, null, null, null, 55, null, null, null,
                null, null),
            Bank(
                Landing,
                null, null, null, null, null, null, 54, null, null, null, 55, null, null, null,
                null, null)),
        Dual(
            125,
            Layer(
                28,
                Bank(Attack, 7, 6, 4, 2, 0, 1, 3, 5),
                Bank(Flight, 7, 6, 4, 2, 0, 1, 3, 5),
                Bank(Parked, null, null, null, 9, null, 8, null, null),
                Bank(Takeoff, 7, 6, 4, 2, 0, 1, 3, 5),
                Bank(Landing, null, null, null, 11, null, 10, null, null)),
            Layer(
                29,
                Bank(Normal, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13),
                Bank(Fire, 31, 30, 28, 26, 24, 22, 20, 18, 16, 17, 19, 21, 23, 25, 27, 29))),
        Single(
            126,
            108,
            Bank(Attack, 64, 65, 67, 69, 71, 73, 75, 77, 79, 78, 76, 74, 72, 70, 68, 66),
            Bank(Flight, 0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48, 52, 56, 60),
            Bank(Parked, 1, 5, 9, 13, 17, 21, 25, 29, 33, 37, 41, 45, 49, 53, 57, 61),
            Bank(TurnLeft, 2, 6, 10, 14, 18, 22, 26, 30, 34, 39, 43, 47, 51, 55, 59, 63),
            Bank(TurnRight, 3, 7, 11, 15, 19, 23, 27, 31, 35, 38, 42, 46, 50, 54, 58, 62),
            Bank(Takeoff, 0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48, 52, 56, 60),
            Bank(Landing, 0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48, 52, 56, 60)),
        Single(
            127,
            178,
            Bank(Attack, 0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75),
            Bank(Flight, 0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75),
            Bank(Parked, 1, 6, 11, 16, 21, 26, 31, 36, 41, 46, 51, 56, 61, 66, 71, 76),
            Bank(TurnLeft, 3, 8, 13, 18, 23, 28, 33, 38, 43, 48, 53, 58, 63, 68, 73, 78),
            Bank(TurnRight, 4, 9, 14, 19, 24, 29, 34, 39, 44, 49, 54, 59, 64, 69, 74, 79),
            Bank(Takeoff, 0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75),
            Bank(Landing, 0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75)),
        Single(
            128,
            26,
            Bank(Attack, 0, 1, 3, 5, 7, 6, 4, 2),
            Bank(Flight, 0, 1, 3, 5, 7, 6, 4, 2),
            Bank(Parked, 8, 9, 11, 13, 15, 14, 12, 10),
            Bank(TurnLeft, 16, 18, 22, 26, 30, 34, 38, 42, 46, 44, 40, 36, 32, 28, 24, 20),
            Bank(TurnRight, 17, 19, 23, 27, 31, 35, 39, 43, 47, 45, 41, 37, 33, 29, 25, 21),
            Bank(Takeoff, 0, 1, 3, 5, 7, 6, 4, 2),
            Bank(Landing, 0, 1, 3, 5, 7, 6, 4, 2)),
        Single(
            129,
            106,
            Bank(Attack, 0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48, 52, 56, 60),
            Bank(Flight, 0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48, 52, 56, 60),
            Bank(Parked, 1, 5, 9, 13, 17, 21, 25, 29, 33, 37, 41, 45, 49, 53, 57, 61),
            Bank(TurnLeft, 2, 6, 10, 14, 18, 22, 26, 30, 34, 39, 43, 47, 51, 55, 59, 63),
            Bank(TurnRight, 3, 7, 11, 15, 19, 23, 27, 31, 35, 38, 42, 46, 50, 54, 58, 62),
            Bank(Takeoff, 0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48, 52, 56, 60),
            Bank(Landing, 0, 4, 8, 12, 16, 20, 24, 28, 32, 36, 40, 44, 48, 52, 56, 60)),
        Single(
            130,
            181,
            Bank(Flight, 0, 3, 9, 15, 21, 27, 33, 41, 47, 42, 34, 28, 22, 16, 10, 4),
            Bank(
                Parked,
                null, null, null, null, null, null, 35, null, null, null, 36, null, null, null,
                null, null),
            Bank(TurnLeft, 1, 5, 11, 17, 23, 29, 37, 43, 48, 46, 40, 32, 26, 19, 14, 8),
            Bank(TurnRight, 2, 7, 13, 20, 25, 31, 39, 45, 49, 44, 38, 30, 24, 18, 12, 6),
            Bank(
                Takeoff,
                null, null, null, null, null, null, 53, null, null, null, 52, null, null, null,
                null, null),
            Bank(
                Landing,
                null, null, null, null, null, null, 51, null, null, null, 50, null, null, null,
                null, null)),
        Single(
            131,
            30,
            Bank(Flight, 2, 3, 5, 7, 9, 8, 6, 4),
            Bank(Parked, null, null, null, 0, null, 1, null, null),
            Bank(Takeoff, 2, 3, 5, 7, 9, 8, 6, 4),
            Bank(Landing, 2, 3, 5, 7, 9, 8, 6, 4)),
        Single(
            132,
            109,
            Bank(Flight, 0, 3, 6, 9, 12, 15, 18, 22, 25, 28, 31, 35, 38, 41, 44, 47),
            Bank(
                Parked,
                null, null, null, null, null, null, 19, null, null, null, 32, null, null, null,
                null, null),
            Bank(TurnLeft, 1, 4, 7, 10, 13, 16, 20, 23, 26, 29, 33, 36, 39, 42, 45, 48),
            Bank(TurnRight, 2, 5, 8, 11, 14, 17, 21, 24, 27, 30, 34, 37, 40, 43, 46, 49),
            Bank(
                Takeoff,
                null, null, null, null, null, null, 50, null, null, null, 51, null, null, null,
                null, null),
            Bank(
                Landing,
                null, null, null, null, null, null, 52, null, null, null, 53, null, null, null,
                null, null)),
        Dual(
            148,
            Layer(
                258,
                Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
                Bank(IdleOrTurn, 0, 1, 2, 3, 6, 7, 10, 11, 14, 15, 12, 13, 8, 9, 4, 5)),
            Layer(
                259,
                Bank(Normal, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2),
                Bank(Fire, 16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18))),
        Dual(
            149,
            Layer(
                260,
                Bank(Move, 0, 2, 4, 6, 7, 5, 3, 1),
                Bank(IdleOrTurn, 8, 10, 12, 14, 16, 18, 20, 22, 23, 21, 19, 17, 15, 13, 11, 9)),
            Layer(
                261,
                Bank(Normal, 16, 18, 20, 22, 24, 26, 28, 30, 31, 29, 27, 25, 23, 21, 19, 17),
                Bank(Fire, 0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1))),
        Dual(
            150,
            Layer(
                265,
                Bank(Move, 0, 2, 4, 6, 7, 5, 3, 1),
                Bank(IdleOrTurn, 8, 10, 12, 14, 16, 18, 20, 22, 23, 21, 19, 17, 15, 13, 11, 9)),
            Layer(
                264,
                Bank(Normal, 16, 18, 20, 22, 24, 26, 28, 30, 31, 29, 27, 25, 23, 21, 19, 17),
                Bank(Fire, 0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1))),
        Dual(
            154,
            Layer(
                263,
                Bank(Move, 7, 6, 4, 2, 0, 1, 3, 5),
                Bank(IdleOrTurn, 23, 22, 20, 18, 16, 14, 12, 10, 8, 9, 11, 13, 15, 17, 19, 21)),
            Layer(
                262,
                Bank(Normal, 31, 30, 28, 26, 24, 22, 20, 18, 16, 17, 19, 21, 23, 25, 27, 29),
                Bank(Fire, 15, 14, 12, 10, 8, 6, 4, 2, 0, 1, 3, 5, 7, 9, 11, 13))),
        Single(
            133,
            195,
            Bank(Move, 0, 2, 4, 6, 7, 5, 3, 1),
            Bank(IdleOrTurn, 8, 10, 12, 14, 16, 18, 20, 22, 23, 21, 19, 17, 15, 13, 11, 9)),
        Single(
            134,
            44,
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
        Single(
            135,
            123,
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
        Single(
            136,
            194,
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(IdleOrTurn, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23)),
        Single(
            137,
            43,
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
        Single(
            138,
            122,
            Bank(Move, 16, 19, 23, 27, 31, 28, 24, 20),
            Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
        Single(
            139,
            193,
            Bank(Move, 0, 1, 2, 3, 4, 5, 6, 7),
            Bank(IdleOrTurn, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23)),
        Single(
            140,
            42,
            Bank(Move, 16, 17, 19, 21, 23, 22, 20, 18),
            Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
        Single(
            141,
            121,
            Bank(Move, 16, 19, 23, 27, 31, 28, 24, 20),
            Bank(IdleOrTurn, 0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2)),
    ];

    /// <summary>Creates and validates all definition-specific directional animation sets.</summary>
    /// <param name="sprites">The sprites available in the sprite archive.</param>
    /// <returns>The animation sets ordered by definition identifier.</returns>
    internal static IReadOnlyList<GameSpriteDirectionalAnimationSet> Create(
        IEnumerable<GameSpriteData> sprites)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        Dictionary<int, GameSpriteData> spritesById;
        try
        {
            spritesById = sprites.ToDictionary(sprite => sprite.Id);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException(
                "Available sprites must be non-null and have unique identifiers.",
                exception);
        }

        return Array.AsReadOnly(Definitions
            .OrderBy(definition => definition.DefinitionId)
            .Select(definition => new GameSpriteDirectionalAnimationSet(
                definition.DefinitionId,
                CreateLayer(definition.Primary, spritesById),
                definition.Secondary is null
                    ? null
                    : CreateLayer(definition.Secondary, spritesById)))
            .ToArray());
    }

    /// <summary>Describes one definition with a single sprite layer.</summary>
    /// <param name="definitionId">The stable object-definition identifier.</param>
    /// <param name="spriteId">The referenced sprite identifier.</param>
    /// <param name="banks">The state-dependent directional banks.</param>
    /// <returns>The definition row.</returns>
    private static DefinitionData Single(int definitionId, int spriteId, params BankData[] banks) =>
        new(definitionId, new LayerData(spriteId, banks), null);

    /// <summary>Describes one definition with a primary and an attached sprite layer.</summary>
    /// <param name="definitionId">The stable object-definition identifier.</param>
    /// <param name="primary">The primary sprite layer.</param>
    /// <param name="secondary">The attached sprite layer.</param>
    /// <returns>The definition row.</returns>
    private static DefinitionData Dual(
        int definitionId,
        LayerData primary,
        LayerData secondary) =>
        new(definitionId, primary, secondary);

    /// <summary>Describes one sprite layer of a definition.</summary>
    /// <param name="spriteId">The referenced sprite identifier.</param>
    /// <param name="banks">The state-dependent directional banks.</param>
    /// <returns>The layer row.</returns>
    private static LayerData Layer(int spriteId, params BankData[] banks) =>
        new(spriteId, banks);

    /// <summary>Describes the animation indices of one state.</summary>
    /// <param name="state">The state selecting this bank.</param>
    /// <param name="indicesByDirection">
    /// The eight or sixteen nullable animation indices ordered clockwise from north.
    /// </param>
    /// <returns>The bank row.</returns>
    private static BankData Bank(
        GameSpriteDirectionalAnimationState state,
        params int?[] indicesByDirection) =>
        new(state, indicesByDirection);

    /// <summary>Creates and validates one directional animation layer.</summary>
    /// <param name="layer">The described layer.</param>
    /// <param name="spritesById">The available sprites keyed by identifier.</param>
    /// <returns>The validated layer.</returns>
    private static GameSpriteDirectionalAnimationLayer CreateLayer(
        LayerData layer,
        IReadOnlyDictionary<int, GameSpriteData> spritesById)
    {
        if (!spritesById.TryGetValue(layer.SpriteId, out GameSpriteData? sprite))
        {
            throw new InvalidDataException(
                $"Directional animation data references missing sprite {layer.SpriteId}.");
        }

        GameSpriteDirectionalAnimationBank[] banks = layer.Banks
            .Select(bank => new GameSpriteDirectionalAnimationBank(
                bank.State,
                bank.IndicesByDirection))
            .ToArray();
        HashSet<int> availableAnimationIndices = sprite.Animations
            .Select(animation => animation.Index)
            .ToHashSet();
        int? missingIndex = banks
            .SelectMany(bank => bank.AnimationIndicesByDirection)
            .FirstOrDefault(index => index.HasValue && !availableAnimationIndices.Contains(index.Value));
        if (missingIndex.HasValue)
        {
            throw new InvalidDataException(
                $"Directional animation data references missing animation {missingIndex.Value} " +
                $"in sprite {layer.SpriteId}.");
        }

        return new GameSpriteDirectionalAnimationLayer(layer.SpriteId, banks);
    }

    /// <summary>One row of the directional animation table.</summary>
    /// <param name="DefinitionId">The stable object-definition identifier.</param>
    /// <param name="Primary">The primary sprite layer.</param>
    /// <param name="Secondary">The optional attached sprite layer.</param>
    private sealed record DefinitionData(
        int DefinitionId,
        LayerData Primary,
        LayerData? Secondary);

    /// <summary>One sprite layer of a table row.</summary>
    /// <param name="SpriteId">The referenced sprite identifier.</param>
    /// <param name="Banks">The state-dependent directional banks.</param>
    private sealed record LayerData(int SpriteId, IReadOnlyList<BankData> Banks);

    /// <summary>The animation indices of one state.</summary>
    /// <param name="State">The state selecting this bank.</param>
    /// <param name="IndicesByDirection">The nullable indices ordered clockwise from north.</param>
    private sealed record BankData(
        GameSpriteDirectionalAnimationState State,
        IReadOnlyList<int?> IndicesByDirection);
}

using static GameCoreLib.Enums.TerrainAttribute;

/// <summary>Estuaries, flooded woodland and coastal channels.</summary>
internal static class DeltaMaps
{
    /// <summary>Builds and validates the maps in this landscape.</summary>
    internal static void Build()
    {
        TidalReach();
        BraidedFord();
        MangroveKeys();
        Floodgate();
        ReedSound();
        SplitCurrent();
    }

    /// <summary>A forked estuary leaves two broad peninsulas and an exposed inland crossing.</summary>
    private static void TidalReach()
    {
        var a = new Arena("TIDAL REACH", 144, 144, 131, Trees);
        var l = a.Land;
        l.Water((39, -5, 6), (50, 23, 3), (49, 39, 6), (63, 53, 9), (67, 69, 4),
            (87, 83, 7), (94, 103, 10), (124, 129, 14), (146, 136, 24));
        l.Water((89, 84, 5), (109, 72, 4), (113, 56, 6), (138, 50, 9), (150, 40, 10));
        l.Water((96, 105, 6), (75, 120, 4), (69, 141, 9));
        l.Ridge((1, 84), (15, 82), (27, 73), (29, 59), (41, 52));
        l.Ridge((69, 17), (83, 28), (85, 38), (97, 45));
        l.Patch(Trees, (14, 112, 5), (28, 102, 3), (46, 103, 6));
        l.Track((8, 41), (32, 32), (61, 32), (71, 41), (80, 57), (98, 62), (131, 76));
        l.Track((29, 133), (49, 114), (54, 91), (60, 82), (87, 55));
        l.Track((52, 94), (73, 99), (107, 96), (121, 104));
        a.Save([new(16, 20), new(126, 91), new(117, 18), new(40, 125),
                new(34, 55), new(83, 64), new(19, 92), new(74, 15)],
            [new(43, 82), new(98, 48), new(70, 105)], [new(68, 45), new(109, 86)]);
    }

    /// <summary>Multiple gravel bars break up a river valley with a narrow western end.</summary>
    private static void BraidedFord()
    {
        var a = new Arena("BRAIDED FORD", 176, 112, 217, NoGo);
        var l = a.Land;
        l.Water((-5, 29, 5), (21, 42, 4), (49, 40, 7), (63, 56, 4), (81, 57, 6),
            (107, 74, 5), (129, 72, 8), (147, 84, 4), (177, 80, 10));
        l.Water((48, 41, 4), (67, 34, 3), (89, 44, 2), (103, 60, 4), (128, 72, 5));
        l.Water((4, 94, 12), (25, 99, 6), (43, 112, 9));
        l.Patch(Trees, (100, 4, 5), (107, 20, 6), (123, 32, 2));
        l.Ridge((155, 7), (152, 25), (135, 39), (120, 40));
        l.Ridge((66, 94), (62, 84), (50, 75), (32, 73), (25, 65));
        l.Track((14, 10), (29, 32), (28, 58), (46, 64), (82, 50), (100, 52), (126, 50), (176, 35));
        l.Track((76, 100), (88, 85), (89, 66), (79, 45), (84, 26));
        l.Track((142, 106), (151, 71), (148, 48));
        a.Save([new(19, 16), new(154, 60), new(123, 17), new(44, 91),
                new(72, 15), new(83, 87), new(18, 59), new(159, 24)],
            [new(64, 46), new(117, 54), new(112, 95)], [new(48, 65), new(138, 39)]);
    }

    /// <summary>Three water mouths cut a wooded headland into an irregular island group.</summary>
    private static void MangroveKeys()
    {
        var a = new Arena("MANGROVE KEYS", 160, 160, 309, Trees);
        var l = a.Land;
        l.Water((-3, 32, 20), (12, 69, 19), (37, 76, 10), (66, 68, 8), (85, 73, 5),
            (102, 61, 7), (116, 28, 7), (93, 1, 19));
        l.Water((64, 70, 7), (50, 97, 5), (62, 121, 12), (58, 158, 19));
        l.Water((155, 141, 22), (151, 110, 10), (127, 89, 11), (106, 90, 8), (84, 72, 6));
        l.Water((75, 63, 4), (71, 39, 4), (60, 26, 4), (64, 0, 5));
        l.Water((157, 51, 11), (141, 65, 6));
        l.Patch(Trees, (100, 130, 4), (114, 151, 4), (135, 153, 5));
        l.Patch(Trees, (6, 125, 6), (32, 119, 3));
        l.Track((15, 102), (48, 99), (71, 92), (99, 106), (111, 107), (137, 71), (141, 34));
        l.Track((38, 122), (39, 87), (48, 53), (64, 39), (89, 38), (134, 50));
        l.Track((83, 39), (80, 65), (86, 97), (83, 129));
        a.Save([new(39, 23), new(121, 119), new(145, 25), new(24, 140),
                new(92, 40), new(30, 103), new(129, 66), new(92, 136)],
            [new(50, 53), new(76, 99), new(9, 94)], [new(98, 109), new(84, 33)]);
    }

    /// <summary>A broken dam borders a broad northern reservoir and a twisting outlet.</summary>
    private static void Floodgate()
    {
        var a = new Arena("FLOODGATE", 144, 144, 444, NoGo);
        var l = a.Land;
        l.Water((50, 0, 10), (54, 18, 9), (46, 36, 16), (67, 49, 21), (83, 53, 15), (90, 31, 5));
        l.Water((78, 64, 6), (81, 83, 4), (101, 100, 7), (119, 94, 4), (145, 108, 6));
        l.Block(Impassable, 43, 66, 49, 5);
        l.Block(Road, 41, 67, 54, 3);
        l.Ridge((6, 87), (23, 76), (24, 54), (32, 48));
        l.Ridge((90, 112), (81, 117), (65, 113), (53, 121), (52, 134));
        l.Patch(Trees, (137, 47, 6), (121, 56, 3), (112, 75, 5));
        l.Track((4, 106), (30, 97), (44, 76), (42, 66), (35, 57), (27, 12));
        l.Track((93, 68), (111, 55), (113, 36), (106, 18));
        l.Track((113, 137), (107, 116), (113, 88), (132, 72));
        a.Save([new(15, 30), new(116, 121), new(112, 17), new(31, 116),
                new(67, 94), new(127, 75), new(15, 66), new(79, 15)],
            [new(100, 71), new(37, 84), new(77, 131)], [new(54, 76), new(104, 49)]);
    }

    /// <summary>A tidal inlet shelters a long spit. Its far end has a single crossing to the eastern shore.</summary>
    private static void ReedSound()
    {
        var a = new Arena("REED SOUND", 176, 144, 9138, Trees);
        var l = a.Land;
        l.Water((3, -3, 32), (41, 12, 21), (58, 31, 16), (87, 32, 19), (111, 54, 15),
            (112, 80, 11), (94, 93, 7), (89, 106, 4));
        l.Water((59, 34, 9), (50, 46, 6), (27, 55, 11), (19, 70, 5));
        l.Water((140, 144, 12), (142, 128, 9), (156, 110, 4));
        l.Patch(Trees, (14, 108, 6), (33, 99, 4), (42, 105, 5));
        l.Patch(Trees, (149, 43, 3), (153, 55, 7), (170, 61, 4));
        l.Patch(Trees, (62, 44, 5), (79, 56, 4), (91, 56, 2));
        l.Ridge((136, 29), (137, 54), (130, 69), (136, 81), (149, 84));
        l.Ridge((72, 143), (74, 128), (61, 108), (63, 96), (77, 89));
        l.Track((3, 85), (34, 81), (53, 67), (81, 72), (99, 65), (128, 73), (164, 94));
        l.Track((34, 81), (52, 97), (52, 120), (83, 117), (111, 124), (125, 108), (129, 72));
        l.Track((117, 4), (135, 23), (156, 32), (150, 43), (143, 69), (154, 89));
        a.Save([new(21, 86), new(153, 21), new(111, 18), new(19, 127),
                new(79, 70), new(156, 95), new(106, 120), new(57, 127)],
            [new(50, 84), new(136, 56), new(78, 136), new(130, 92)], [new(106, 39), new(69, 96)]);
    }

    /// <summary>A winding mountain river forks around a low island with two contested oil fields.</summary>
    private static void SplitCurrent()
    {
        var a = new Arena("SPLIT CURRENT", 144, 176, 832, NoGo);
        var l = a.Land;
        l.Water((118, -4, 9), (96, 27, 5), (101, 42, 7), (82, 57, 6), (53, 62, 5),
            (39, 82, 7), (48, 96, 4), (76, 110, 8), (69, 126, 4), (42, 140, 6), (35, 177, 12));
        l.Water((83, 56, 5), (98, 71, 6), (90, 90, 4), (93, 101, 5), (76, 110, 4));
        l.Ridge((0, 40), (21, 35), (43, 42), (67, 31), (74, 12));
        l.Ridge((98, 175), (96, 154), (113, 132), (131, 127), (142, 114));
        l.Patch(Trees, (5, 116, 7), (23, 105, 4), (28, 90, 3));
        l.Patch(Trees, (136, 52, 7), (122, 62, 4), (114, 84, 3));
        l.Patch(Trees, (48, 168, 4), (68, 153, 6), (79, 149, 3));
        l.Track((8, 24), (35, 19), (58, 35), (67, 49), (65, 75), (76, 93), (100, 103), (143, 89));
        l.Track((3, 71), (26, 68), (52, 85), (68, 85), (83, 78), (106, 51), (117, 22));
        l.Track((17, 162), (34, 121), (67, 120), (97, 139), (118, 166));
        a.Save([new(20, 17), new(120, 151), new(122, 34), new(21, 141),
                new(68, 16), new(76, 136), new(18, 68), new(120, 102)],
            [new(58, 79), new(80, 95), new(55, 48), new(42, 115)], [new(114, 72), new(86, 162)]);
    }
}

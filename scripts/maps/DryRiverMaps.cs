using static GameCoreLib.Enums.TerrainAttribute;

/// <summary>Dry River basins, seasonal watercourses and sandstone spurs.</summary>
internal static class DryRiverMaps
{
    /// <summary>Builds and validates the maps in this landscape.</summary>
    internal static void Build()
    {
        SaltFlats();
        DustDevil();
        LostOasis();
        LongMarch();
        WadiRun();
        AmberBasin();
    }

    /// <summary>A largely open salt pan runs into shallow pools between two rocky margins.</summary>
    private static void SaltFlats()
    {
        var a = new Arena("SALT FLATS", 144, 144, 291, Impassable);
        var l = a.Land;
        l.Water((0, 27, 8), (19, 46, 6), (27, 46, 3));
        l.Water((47, 56, 6), (57, 55, 3));
        l.Water((66, 75, 4), (74, 88, 8), (88, 87, 2));
        l.Water((94, 92, 3), (108, 110, 4), (101, 125, 6), (108, 144, 11));
        l.Ridge((40, 4), (38, 17), (56, 32), (78, 35));
        l.Ridge((3, 125), (22, 107), (48, 105), (67, 117));
        l.Ridge((112, 23), (105, 45), (116, 64), (139, 66));
        l.Patch(Trees, (4, 58, 4), (23, 55, 2));
        l.Patch(Impassable, (122, 18, 3), (141, 35, 5));
        l.Track((8, 94), (30, 79), (52, 75), (73, 60), (100, 57), (142, 41));
        l.Track((86, 2), (78, 24), (80, 52), (95, 74), (127, 92), (131, 135));
        a.Save([new(21, 17), new(126, 117), new(95, 23), new(36, 124),
                new(20, 77), new(115, 81), new(77, 54), new(79, 125)],
            [new(50, 88), new(96, 93), new(132, 51)], [new(37, 45), new(93, 52)]);
    }

    /// <summary>Wind-scoured bluffs and a series of short ravines shelter the wells along a bend.</summary>
    private static void DustDevil()
    {
        var a = new Arena("DUST DEVIL", 160, 160, 55, Impassable);
        var l = a.Land;
        l.Ridge((4, 53), (27, 51), (44, 37), (47, 19));
        l.Ridge((20, 80), (54, 60), (62, 41), (75, 31), (88, 30));
        l.Ridge((76, 52), (95, 44), (113, 48), (128, 40), (139, 26));
        l.Ridge((134, 64), (111, 76), (106, 92), (119, 108), (144, 107));
        l.Ridge((100, 126), (84, 99), (88, 79), (106, 62));
        l.Ridge((71, 72), (64, 83), (64, 113), (55, 132), (41, 136));
        l.Ridge((0, 143), (31, 119), (44, 99));
        l.Patch(Impassable, (119, 159, 7), (134, 135, 4), (146, 132, 5));
        l.Patch(Trees, (127, 80, 3), (140, 91, 4));
        l.Water((8, 6, 8), (32, 1, 5));
        l.Track((1, 96), (24, 91), (58, 67), (88, 60), (117, 69), (133, 63), (159, 39));
        l.Track((51, 1), (64, 27), (73, 51), (76, 78), (72, 97), (83, 140), (98, 160));
        a.Save([new(30, 24), new(115, 123), new(115, 20), new(17, 107),
                new(75, 16), new(72, 136), new(47, 88), new(143, 78)],
            [new(39, 60), new(83, 64), new(98, 97), new(38, 138)], [new(74, 113), new(130, 54)]);
    }

    /// <summary>A sheltered oasis, a dry side valley and a spring on the edge of a sandy plain.</summary>
    private static void LostOasis()
    {
        var a = new Arena("LOST OASIS", 144, 144, 7031, Trees);
        var l = a.Land;
        l.Patch(Trees, (47, 48, 13), (61, 65, 16), (90, 60, 10));
        l.Water((49, 41, 9), (57, 65, 13), (69, 72, 8), (85, 64, 6), (94, 67, 3));
        l.Water((41, 90, 4), (38, 99, 6));
        l.Water((124, 101, 9), (146, 96, 6));
        l.Patch(Trees, (127, 111, 4), (142, 105, 6));
        l.Ridge((15, 2), (29, 25), (58, 28), (72, 32), (77, 45));
        l.Ridge((110, 64), (100, 84), (81, 97), (65, 95), (54, 108));
        l.Ridge((115, 0), (111, 20), (122, 44), (143, 48));
        l.Track((16, 5), (24, 36), (31, 61), (20, 85), (28, 110), (45, 122), (80, 121));
        l.Track((33, 72), (51, 87), (83, 88), (102, 69), (106, 38), (98, 12));
        l.Track((84, 88), (109, 110), (118, 144));
        a.Save([new(19, 45), new(111, 120), new(95, 22), new(24, 123),
                new(58, 130), new(124, 66), new(56, 14), new(15, 83)],
            [new(71, 86), new(88, 50), new(92, 105)], [new(46, 77), new(130, 31)]);
    }

    /// <summary>A caravan route climbs a long valley before turning to follow a seasonal stream.</summary>
    private static void LongMarch()
    {
        var a = new Arena("LONG MARCH", 176, 112, 327, NoGo);
        var l = a.Land;
        l.Water((0, 85, 10), (28, 80, 5), (40, 65, 4), (57, 61, 3), (64, 52, 4));
        l.Water((84, 42, 3), (103, 45, 6), (125, 27, 5), (135, 3, 9));
        l.Ridge((0, 48), (15, 38), (49, 38), (68, 21), (71, 0));
        l.Ridge((39, 109), (56, 84), (79, 75), (89, 61), (112, 60), (134, 48));
        l.Ridge((118, 110), (123, 86), (144, 67), (173, 64));
        l.Patch(Impassable, (88, 13, 5), (106, 17, 3));
        l.Patch(Impassable, (151, 92, 4), (173, 88, 6));
        l.Patch(Trees, (5, 68, 4), (20, 73, 3));
        l.Track((0, 61), (28, 54), (48, 47), (74, 53), (94, 55), (125, 41), (147, 45), (175, 32));
        l.Track((23, 0), (38, 19), (36, 52), (47, 76), (75, 90), (104, 85), (134, 91), (159, 106));
        l.Track((97, 88), (107, 73), (104, 54), (97, 33), (73, 20));
        a.Save([new(16, 19), new(145, 90), new(156, 23), new(50, 92),
                new(57, 27), new(108, 81), new(18, 55), new(135, 53)],
            [new(79, 60), new(98, 30), new(24, 99), new(166, 74)], [new(53, 73), new(123, 66)]);
    }

    /// <summary>A seasonal channel leaves sandbars among steep bends and a high northern trail.</summary>
    private static void WadiRun()
    {
        var a = new Arena("WADI RUN", 192, 128, 2934, NoGo);
        var l = a.Land;
        l.Water((-4, 62, 7), (19, 64, 4), (32, 80, 3), (42, 81, 6));
        l.Water((57, 76, 4), (70, 66, 6), (73, 49, 3));
        l.Water((81, 44, 5), (96, 39, 4), (108, 46, 7), (118, 67, 3));
        l.Water((124, 83, 6), (137, 88, 8), (154, 80, 3));
        l.Water((167, 73, 4), (177, 52, 7), (193, 49, 10));
        l.Patch(Trees, (57, 85, 4), (71, 79, 3));
        l.Patch(Trees, (144, 75, 3), (157, 69, 4));
        l.Ridge((4, 41), (32, 43), (46, 60), (53, 58), (61, 31), (86, 16));
        l.Ridge((103, 1), (123, 23), (154, 29), (160, 45));
        l.Ridge((31, 116), (64, 106), (88, 83), (92, 63));
        l.Ridge((104, 119), (119, 102), (145, 110), (164, 97), (191, 91));
        l.Patch(Impassable, (126, 6, 6), (144, 13, 3));
        l.Patch(Impassable, (2, 108, 4), (10, 102, 3));
        l.Track((5, 18), (31, 29), (51, 31), (69, 36), (81, 56), (98, 72), (135, 62), (165, 39), (190, 33));
        l.Track((12, 121), (37, 96), (54, 77), (56, 51), (49, 30));
        l.Track((81, 123), (99, 97), (112, 92), (145, 59), (147, 22));
        a.Save([new(20, 21), new(173, 109), new(173, 19), new(49, 106),
                new(100, 94), new(134, 45), new(91, 17), new(14, 86)],
            [new(76, 94), new(98, 55), new(162, 62), new(47, 42)], [new(108, 18), new(117, 73)]);
    }

    /// <summary>Three low saddles lead into an arid hollow, with a second route along an ancient shoreline.</summary>
    private static void AmberBasin()
    {
        var a = new Arena("AMBER BASIN", 160, 160, 2646, Impassable);
        var l = a.Land;
        l.Ridge((51, 57), (68, 44), (96, 40), (110, 51), (118, 76));
        l.Ridge((115, 93), (92, 104), (74, 125), (43, 122), (27, 111));
        l.Ridge((14, 93), (41, 91), (47, 72));
        l.Ridge((14, 45), (34, 39), (40, 20), (61, 4));
        l.Ridge((128, 0), (124, 29), (137, 40), (156, 40));
        l.Ridge((97, 160), (109, 132), (134, 123), (153, 98));
        l.Water((0, 134, 9), (16, 151, 11), (39, 162, 7));
        l.Water((63, 96, 5), (75, 88, 7), (88, 86, 3));
        l.Patch(Trees, (45, 158, 4), (52, 146, 7), (36, 142, 4));
        l.Patch(Trees, (59, 86, 3), (63, 82, 4));
        l.Patch(Impassable, (74, 21, 4), (90, 12, 7));
        l.Patch(Impassable, (146, 50, 5), (135, 68, 4));
        l.Track((0, 29), (27, 54), (46, 66), (74, 62), (101, 73), (122, 88), (144, 91), (159, 84));
        l.Track((70, 1), (59, 25), (61, 63), (47, 82), (48, 106), (61, 123), (77, 158));
        l.Track((95, 26), (89, 49), (100, 72), (91, 98), (106, 114), (136, 141));
        a.Save([new(17, 18), new(133, 139), new(110, 18), new(17, 113),
                new(28, 71), new(139, 88), new(81, 62), new(75, 140)],
            [new(51, 107), new(100, 90), new(63, 32), new(45, 48)], [new(99, 119), new(118, 42)]);
    }
}

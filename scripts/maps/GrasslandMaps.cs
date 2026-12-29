using static GameCoreLib.Enums.TerrainAttribute;

/// <summary>Olive Grassland valleys with layered tree cover and glacial ponds.</summary>
internal static class GrasslandMaps
{
    /// <summary>Builds and validates the maps in this landscape.</summary>
    internal static void Build()
    {
        PineHollow();
        TwinLakes();
        HighMeadow();
        ThornMaze();
        FernVale();
        Moorland();
    }

    /// <summary>Rough north-facing crags shelter woodland trails and a dry central depression.</summary>
    private static void PineHollow()
    {
        var a = new Arena("PINE HOLLOW", 160, 160, 138, Trees);
        var l = a.Land;
        l.Patch(Trees, (0, 27, 8), (17, 44, 5), (37, 46, 9), (57, 55, 3));
        l.Patch(Trees, (48, 0, 6), (50, 25, 4), (39, 43, 6));
        l.Patch(Trees, (13, 144, 9), (21, 132, 6), (46, 123, 8), (51, 101, 5));
        l.Patch(Trees, (159, 93, 10), (138, 82, 5), (111, 87, 7), (93, 107, 6), (92, 130, 3));
        l.Patch(Trees, (115, 3, 5), (109, 16, 8), (91, 29, 3));
        l.Ridge((22, 107), (43, 96), (60, 101), (83, 88), (85, 72));
        l.Ridge((96, 59), (110, 67), (136, 60), (146, 41));
        l.Ridge((99, 138), (119, 130), (128, 115), (149, 122));
        l.Water((60, 86, 6), (56, 76, 8), (41, 69, 4));
        l.Water((161, 17, 8), (133, 16, 4), (127, 24, 5));
        l.Track((0, 73), (20, 77), (34, 88), (53, 96), (79, 81), (101, 75), (127, 46), (152, 32));
        l.Track((72, 7), (75, 38), (66, 55), (73, 82), (69, 116), (87, 159));
        l.Track((15, 13), (32, 29), (64, 34), (74, 40));
        a.Save([new(23, 18), new(122, 102), new(124, 43), new(36, 144),
                new(20, 73), new(108, 144), new(74, 36), new(71, 114)],
            [new(98, 75), new(37, 94), new(145, 137)], [new(87, 55), new(49, 112)]);
    }

    /// <summary>A winding shoreline and a short portage connect two different lake basins.</summary>
    private static void TwinLakes()
    {
        var a = new Arena("TWIN LAKES", 176, 112, 282, Trees);
        var l = a.Land;
        l.Water((28, 54, 6), (44, 42, 15), (68, 51, 11), (63, 66, 7), (78, 80, 5));
        l.Water((96, 20, 5), (103, 44, 7), (129, 56, 16), (145, 47, 10), (159, 53, 5));
        l.Patch(Open, (127, 54, 6), (119, 49, 3));
        l.Patch(Trees, (128, 57, 4));
        l.Patch(Trees, (78, 17, 3), (83, 37, 4), (70, 32, 4));
        l.Ridge((4, 79), (33, 75), (41, 65), (55, 68));
        l.Ridge((115, 109), (111, 84), (127, 77), (147, 84));
        l.Track((2, 33), (28, 20), (56, 23), (79, 39), (90, 60), (112, 81), (149, 91), (176, 86));
        l.Track((33, 96), (62, 86), (83, 62), (98, 57), (115, 31), (137, 24), (157, 2));
        l.Track((19, 100), (22, 64), (14, 34));
        a.Save([new(18, 19), new(149, 94), new(152, 20), new(49, 93),
                new(14, 59), new(109, 23), new(60, 15), new(93, 74)],
            [new(84, 50), new(100, 100), new(163, 70)], [new(35, 67), new(124, 30)]);
    }

    /// <summary>A long escarpment crosses the valley in several steps with offset gaps and side roads.</summary>
    private static void HighMeadow()
    {
        var a = new Arena("HIGH MEADOW", 144, 144, 703, Trees);
        var l = a.Land;
        l.Ridge((43, 0), (45, 28), (32, 45), (29, 60), (11, 72), (0, 72));
        l.Ridge((75, 23), (66, 46), (48, 51), (41, 66));
        l.Ridge((45, 82), (79, 67), (88, 52), (106, 43), (136, 47));
        l.Ridge((61, 93), (85, 86), (101, 69), (121, 67), (144, 79));
        l.Ridge((21, 143), (32, 119), (51, 112), (60, 103));
        l.Water((0, 92, 11), (18, 94, 6), (36, 89, 3));
        l.Water((141, 132, 13), (114, 118, 5), (102, 122, 4));
        l.Patch(Trees, (94, 17, 6), (88, 26, 4), (92, 39, 3));
        l.Patch(Trees, (88, 146, 8), (78, 130, 3), (74, 116, 5));
        l.Track((16, 8), (20, 36), (43, 67), (69, 79), (97, 82), (114, 93), (143, 95));
        l.Track((20, 137), (31, 112), (65, 78), (74, 48), (107, 23), (133, 16));
        a.Save([new(14, 21), new(107, 99), new(116, 19), new(17, 120),
                new(41, 70), new(124, 57), new(61, 19), new(53, 127)],
            [new(85, 61), new(82, 98), new(47, 43)], [new(40, 105), new(79, 74)]);
    }

    /// <summary>Broken tree lines enclose small glades between an oxbow and a hillside trail.</summary>
    private static void ThornMaze()
    {
        var a = new Arena("THORN MAZE", 144, 144, 567, Trees);
        var l = a.Land;
        l.Patch(Trees, (10, 0, 8), (21, 13, 3), (28, 31, 6), (48, 30, 4));
        l.Patch(Trees, (5, 65, 6), (35, 64, 3), (42, 52, 4), (66, 50, 3), (78, 33, 5));
        l.Patch(Trees, (109, 9, 8), (117, 29, 3), (103, 50, 6), (107, 68, 3));
        l.Patch(Trees, (58, 60, 3), (55, 80, 5), (72, 97, 4), (89, 94, 6), (94, 76, 3));
        l.Patch(Trees, (140, 70, 8), (128, 89, 4), (115, 100, 3), (111, 124, 7));
        l.Patch(Trees, (44, 139, 5), (52, 111, 6), (41, 102, 4));
        l.Water((0, 97, 8), (20, 108, 3), (34, 101, 6), (33, 89, 4));
        l.Ridge((49, 8), (56, 21), (74, 24), (89, 19));
        l.Ridge((144, 117), (124, 113), (119, 87), (123, 77));
        l.Track((10, 38), (34, 47), (48, 40), (65, 42), (79, 57), (76, 76), (89, 100), (81, 140));
        l.Track((16, 130), (45, 116), (58, 92), (74, 76), (107, 77), (126, 62), (143, 42));
        a.Save([new(18, 44), new(128, 126), new(126, 49), new(25, 126),
                new(42, 80), new(94, 28), new(75, 68), new(80, 116)],
            [new(48, 20), new(51, 125), new(103, 91)], [new(62, 38), new(49, 98)]);
    }

    /// <summary>A shaded valley descends between two broken forest ridges towards a small lake.</summary>
    private static void FernVale()
    {
        var a = new Arena("FERN VALE", 144, 176, 8752, Trees);
        var l = a.Land;
        l.Ridge((1, 72), (24, 66), (38, 48), (36, 27), (48, 4));
        l.Ridge((63, 23), (65, 47), (48, 68), (43, 89), (28, 107), (7, 112));
        l.Ridge((124, 1), (102, 30), (100, 54), (80, 83), (74, 109));
        l.Ridge((141, 61), (112, 82), (105, 100), (90, 116), (95, 137));
        l.Patch(Trees, (47, 21, 4), (50, 37, 7), (42, 51, 3));
        l.Patch(Trees, (0, 40, 4), (19, 52, 4));
        l.Patch(Trees, (75, 4, 6), (83, 16, 5), (79, 32, 3));
        l.Patch(Trees, (133, 87, 6), (119, 106, 4), (131, 117, 6));
        l.Patch(Trees, (36, 123, 7), (27, 131, 3), (18, 146, 5));
        l.Water((54, 138, 8), (67, 144, 14), (74, 165, 6), (101, 173, 4));
        l.Water((101, 78, 4), (91, 93, 5), (88, 106, 2));
        l.Track((90, 0), (89, 39), (73, 56), (69, 75), (54, 96), (59, 117), (81, 132), (124, 141));
        l.Track((5, 85), (26, 78), (55, 80), (86, 59), (122, 49), (143, 28));
        l.Track((31, 175), (46, 152), (44, 132), (57, 118), (88, 121), (142, 106));
        l.Track((12, 4), (25, 30), (32, 54), (55, 80));
        a.Save([new(15, 23), new(119, 148), new(122, 41), new(41, 154),
                new(17, 88), new(113, 120), new(76, 53), new(57, 114)],
            [new(33, 54), new(69, 84), new(98, 144), new(116, 77)], [new(81, 116), new(90, 24)]);
    }

    /// <summary>Peat pools and wooded islands leave a choice of two dry routes around the marsh.</summary>
    private static void Moorland()
    {
        var a = new Arena("MOORLAND", 160, 144, 624, NoGo);
        var l = a.Land;
        l.Water((0, 5, 15), (22, 16, 7), (43, 11, 5));
        l.Water((28, 55, 5), (42, 65, 11), (60, 59, 7), (68, 46, 4));
        l.Water((30, 82, 4), (39, 93, 7), (56, 88, 4));
        l.Water((79, 70, 5), (91, 81, 9), (114, 77, 6), (122, 84, 5));
        l.Water((80, 107, 6), (86, 116, 4));
        l.Water((141, 8, 8), (132, 22, 4));
        l.Patch(Trees, (78, 0, 7), (91, 20, 4), (96, 41, 7), (110, 53, 3));
        l.Patch(Trees, (143, 55, 8), (134, 74, 3));
        l.Patch(Trees, (13, 144, 10), (28, 124, 4), (28, 110, 3));
        l.Patch(Trees, (108, 139, 4), (118, 120, 6), (133, 113, 3));
        l.Ridge((17, 0), (17, 24), (43, 32), (58, 24));
        l.Ridge((65, 143), (55, 123), (64, 106), (65, 89));
        l.Ridge((127, 95), (141, 100), (159, 98));
        l.Track((2, 54), (31, 40), (59, 37), (85, 49), (89, 63), (122, 61), (147, 38), (159, 40));
        l.Track((9, 47), (16, 76), (12, 96), (32, 103), (64, 99), (98, 96), (129, 106), (158, 133));
        l.Track((70, 19), (79, 40), (67, 70), (72, 86), (102, 106), (91, 144));
        a.Save([new(25, 38), new(143, 127), new(107, 21), new(45, 122),
                new(15, 92), new(142, 83), new(65, 19), new(97, 111)],
            [new(70, 78), new(114, 58), new(40, 79)], [new(47, 46), new(113, 97)]);
    }
}

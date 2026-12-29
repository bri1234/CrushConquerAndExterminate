using static GameCoreLib.Enums.TerrainAttribute;

/// <summary>Rock basins, dry washes and exposed ridgelines in the Ochre Desert.</summary>
internal static class DesertMaps
{
    /// <summary>Builds and validates the maps in this landscape.</summary>
    internal static void Build()
    {
        SunderRidge();
        ScarabPass();
        BrokenCrown();
        RedFault();
        CopperShelf();
        NeedleGap();
    }

    /// <summary>A fractured tableland separates three valleys with distinct approaches to the centre.</summary>
    private static void SunderRidge()
    {
        var a = new Arena("SUNDER RIDGE", 144, 144, 910, NoGo);
        var l = a.Land;
        l.Ridge((13, 61), (20, 42), (37, 39), (46, 31), (49, 13));
        l.Ridge((54, 46), (44, 58), (23, 63), (14, 79), (2, 81));
        l.Ridge((95, 4), (91, 24), (104, 35), (125, 35), (140, 50));
        l.Ridge((39, 101), (37, 82), (50, 77), (60, 59), (80, 52), (89, 39));
        l.Ridge((109, 64), (89, 66), (69, 82), (65, 98), (44, 115), (46, 132));
        l.Ridge((89, 128), (90, 106), (104, 97), (113, 81), (134, 83));
        l.Ridge((122, 106), (132, 103), (143, 89));
        l.Water((115, 3, 5), (121, 17, 7), (135, 23, 3));
        l.Patch(Impassable, (97, 81, 3), (83, 92, 4));
        l.Track((5, 107), (26, 107), (48, 96), (59, 78), (74, 69), (109, 53), (136, 60));
        l.Track((75, 67), (77, 41), (65, 32), (65, 8));
        a.Save([new(21, 21), new(119, 124), new(113, 50), new(23, 115),
                new(74, 28), new(72, 119), new(25, 82), new(59, 67)],
            [new(50, 91), new(74, 68), new(118, 91)], [new(45, 50), new(83, 86)]);
    }

    /// <summary>A broad pass narrows eastward between parallel, broken ledges.</summary>
    private static void ScarabPass()
    {
        var a = new Arena("SCARAB PASS", 176, 112, 381, NoGo);
        var l = a.Land;
        l.Ridge((0, 27), (17, 36), (43, 34), (57, 48), (73, 52));
        l.Ridge((93, 52), (106, 43), (119, 42), (136, 25), (167, 33));
        l.Ridge((162, 46), (141, 43), (135, 52), (119, 54));
        l.Ridge((143, 88), (127, 76), (95, 70), (79, 84), (46, 80), (30, 66), (9, 64));
        l.Ridge((72, 5), (78, 20), (89, 27), (98, 26));
        l.Patch(Impassable, (62, 16, 3), (58, 31, 5), (64, 34, 3));
        l.Patch(NoGo, (51, 109, 6), (57, 97, 3));
        l.Water((175, 101, 12), (164, 87, 5), (167, 75, 4));
        l.Track((0, 55), (29, 49), (53, 65), (80, 61), (106, 57), (129, 63), (152, 55), (175, 63));
        l.Track((47, 105), (54, 76), (53, 65), (36, 39), (43, 9));
        l.Track((105, 57), (115, 38), (116, 22), (141, 3));
        a.Save([new(19, 17), new(147, 67), new(151, 16), new(25, 92),
                new(83, 38), new(112, 92), new(113, 16), new(67, 96)],
            [new(22, 53), new(74, 63), new(127, 57)], [new(44, 59), new(143, 39)]);
    }

    /// <summary>The remains of an impact basin are open to the north and eroded into terraces to the west.</summary>
    private static void BrokenCrown()
    {
        var a = new Arena("BROKEN CROWN", 160, 160, 192, NoGo);
        var l = a.Land;
        l.Ridge((75, 37), (96, 43), (103, 55), (120, 61), (121, 78));
        l.Ridge((118, 95), (101, 108), (88, 110), (74, 124), (49, 120), (36, 102));
        l.Ridge((29, 87), (38, 68), (36, 58), (45, 39), (58, 38));
        l.Ridge((22, 45), (24, 66), (13, 82), (11, 99));
        l.Ridge((64, 58), (53, 77), (55, 94), (70, 105), (90, 95));
        l.Patch(Impassable, (78, 65, 4), (86, 69, 6), (82, 80, 3));
        l.Patch(Impassable, (112, 140, 4), (106, 127, 3));
        l.Water((0, 137, 13), (11, 143, 8), (17, 159, 7));
        l.Ridge((131, 47), (144, 52), (158, 47));
        l.Track((0, 105), (23, 102), (48, 86), (71, 87), (88, 85), (100, 79), (131, 92), (150, 87));
        l.Track((49, 86), (44, 60), (58, 43), (62, 14));
        a.Save([new(29, 20), new(135, 127), new(143, 68), new(38, 136),
                new(67, 21), new(87, 139), new(18, 110), new(112, 23)],
            [new(69, 89), new(102, 69), new(43, 58), new(120, 103)], [new(67, 56), new(92, 104)]);
    }

    /// <summary>A dry fault splits into overlapping spurs above a flooded quarry.</summary>
    private static void RedFault()
    {
        var a = new Arena("RED FAULT", 144, 144, 867, Impassable);
        var l = a.Land;
        l.Ridge((0, 109), (24, 96), (32, 82), (56, 70), (72, 49), (78, 26), (104, 5));
        l.Ridge((62, 141), (64, 125), (75, 112), (81, 85), (103, 64), (132, 54), (142, 35));
        l.Ridge((0, 62), (9, 54), (29, 53), (41, 38), (61, 31));
        l.Ridge((69, 79), (72, 67), (91, 44), (116, 34));
        l.Water((101, 143, 13), (99, 121, 7), (107, 108, 8), (131, 101, 4));
        l.Patch(NoGo, (36, 112, 4), (45, 104, 6), (55, 91, 2));
        l.Track((13, 133), (25, 101), (50, 81), (84, 55), (102, 51), (112, 24));
        l.Track((11, 19), (32, 33), (59, 45), (67, 65), (79, 80), (102, 86), (120, 76), (144, 81));
        l.Track((119, 77), (124, 92), (122, 114), (136, 133));
        a.Save([new(20, 27), new(124, 125), new(110, 15), new(24, 120),
                new(17, 71), new(110, 84), new(58, 14), new(60, 105)],
            [new(47, 59), new(80, 65), new(133, 41)], [new(65, 84), new(96, 41)]);
    }

    /// <summary>Several shelves step down from the western uplands into a flooded copper pit.</summary>
    private static void CopperShelf()
    {
        var a = new Arena("COPPER SHELF", 160, 144, 5147, NoGo);
        var l = a.Land;
        l.Ridge((1, 44), (25, 39), (46, 22), (54, 0));
        l.Ridge((81, 8), (68, 35), (47, 42), (38, 63), (15, 79), (0, 76));
        l.Ridge((3, 108), (31, 99), (49, 79), (64, 77), (84, 59), (90, 37), (110, 20));
        l.Ridge((121, 34), (132, 41), (139, 55), (155, 61));
        l.Ridge((64, 142), (60, 122), (75, 96), (91, 85), (96, 68), (113, 56));
        l.Ridge((140, 138), (129, 122), (108, 120), (92, 102));
        l.Water((119, 72, 6), (109, 88, 12), (117, 100, 6), (129, 91, 4));
        l.Patch(Impassable, (38, 130, 5), (45, 114, 3), (55, 106, 3));
        l.Patch(Impassable, (139, 2, 4), (141, 13, 3));
        l.Track((15, 141), (23, 113), (46, 91), (60, 55), (84, 47), (103, 47), (134, 66), (152, 72));
        l.Track((4, 54), (32, 52), (56, 63), (80, 91), (76, 110), (100, 143));
        l.Track((69, 59), (95, 31), (101, 1));
        l.Track((3, 10), (28, 27), (32, 52));
        a.Save([new(22, 16), new(142, 100), new(120, 16), new(22, 123),
                new(17, 59), new(86, 116), new(73, 48), new(53, 91)],
            [new(37, 75), new(92, 65), new(117, 44), new(119, 132)], [new(62, 28), new(73, 87)]);
    }

    /// <summary>A narrow route through sandstone pillars rewards control of the open flanks.</summary>
    private static void NeedleGap()
    {
        var a = new Arena("NEEDLE GAP", 176, 128, 1358, Impassable);
        var l = a.Land;
        l.Ridge((50, 2), (43, 21), (50, 32), (44, 47), (24, 57), (6, 55));
        l.Ridge((71, 116), (67, 96), (48, 79), (50, 62), (71, 48), (73, 27));
        l.Ridge((93, 0), (89, 13), (101, 39), (93, 51));
        l.Ridge((103, 73), (103, 87), (118, 95), (126, 118));
        l.Ridge((141, 71), (117, 58), (119, 41), (139, 29), (140, 9));
        l.Ridge((169, 99), (142, 94), (134, 81));
        l.Patch(Impassable, (77, 60, 5), (87, 47, 3));
        l.Patch(Impassable, (90, 88, 3), (96, 71, 5));
        l.Patch(Impassable, (5, 88, 4), (24, 87, 6), (38, 96, 2));
        l.Patch(NoGo, (167, 42, 6), (147, 50, 3));
        l.Track((13, 104), (33, 79), (62, 68), (87, 65), (103, 56), (125, 57), (151, 34), (175, 30));
        l.Track((37, 1), (29, 29), (57, 46), (62, 68), (83, 93), (104, 119));
        l.Track((102, 3), (110, 30), (104, 56), (120, 78), (161, 84));
        a.Save([new(20, 21), new(148, 111), new(157, 17), new(50, 110),
                new(67, 16), new(111, 76), new(26, 71), new(91, 107)],
            [new(83, 71), new(118, 21), new(148, 61), new(53, 44)], [new(65, 80), new(103, 45)]);
    }
}

using static GameCoreLib.Enums.TerrainAttribute;

/// <summary>Flooded industrial districts, derelict freight yards and broken urban routes.</summary>
internal static class CityMaps
{
    /// <summary>Builds and validates the maps in this landscape.</summary>
    internal static void Build()
    {
        IronOrbit();
        Switchyard();
        LockNine();
        BlackSite();
        EastWharf();
        OldFoundry();
    }

    /// <summary>A former bypass skirts a sunken district and disappears under the eastern reservoir.</summary>
    private static void IronOrbit()
    {
        var a = new Arena("IRON ORBIT", 144, 144, 76, NoGo);
        var l = a.Land;
        l.Water((119, 8, 8), (143, 17, 16), (133, 45, 10), (110, 63, 8), (107, 86, 5));
        l.Block(DeepWater, 49, 48, 34, 20);
        l.Block(DeepWater, 70, 67, 16, 23);
        l.Block(DeepWater, 85, 78, 20, 7);
        l.Block(Impassable, 52, 47, 10, 8);
        l.Block(Impassable, 43, 74, 19, 9);
        l.Block(Impassable, 53, 84, 9, 6);
        l.Block(Impassable, 5, 37, 25, 6);
        l.Block(Impassable, 37, 9, 7, 18);
        l.Block(Impassable, 83, 115, 9, 22);
        l.Block(Impassable, 97, 93, 19, 4);
        l.Patch(Impassable, (46, 112, 6), (29, 118, 3));
        l.Track((0, 58), (24, 58), (48, 31), (88, 31), (102, 47), (110, 67), (95, 92),
            (77, 102), (48, 102), (31, 87), (24, 58));
        l.Block(Road, 65, 0, 3, 104);
        l.Block(Road, 0, 68, 96, 3);
        l.Block(Road, 94, 40, 4, 104);
        l.Track((78, 101), (59, 124), (59, 143));
        l.Track((95, 93), (122, 70), (143, 68));
        l.Block(Impassable, 9, 94, 8, 12);
        l.Block(Impassable, 13, 104, 13, 4);
        l.Block(Impassable, 40, 44, 5, 11);
        l.Block(Impassable, 71, 5, 9, 6);
        l.Block(Impassable, 96, 35, 13, 5);
        l.Block(Impassable, 101, 127, 6, 14);
        l.Block(Impassable, 131, 81, 11, 6);
        a.Save([new(15, 20), new(119, 114), new(98, 16), new(33, 99),
                new(18, 75), new(92, 54), new(58, 18), new(64, 124)],
            [new(43, 61), new(131, 77), new(76, 96)], [new(37, 35), new(97, 105)]);
    }

    /// <summary>Abandoned sidings run diagonally across an old river crossing.</summary>
    private static void Switchyard()
    {
        var a = new Arena("SWITCHYARD", 176, 112, 418, Impassable);
        var l = a.Land;
        l.Water((50, 0, 8), (45, 19, 5), (54, 29, 5), (51, 53, 3), (30, 78, 5), (17, 108, 11));
        l.Block(DeepWater, 112, 66, 64, 9);
        l.Block(DeepWater, 115, 74, 6, 25);
        l.Block(Impassable, 4, 54, 24, 6);
        l.Block(Impassable, 57, 8, 7, 22);
        l.Block(Impassable, 69, 37, 23, 5);
        l.Block(Impassable, 83, 47, 19, 4);
        l.Block(Impassable, 133, 7, 5, 25);
        l.Block(Impassable, 124, 26, 10, 6);
        l.Block(Impassable, 143, 87, 11, 6);
        l.Patch(Impassable, (57, 86, 4), (77, 68, 3));
        l.Patch(Impassable, (100, 79, 3), (103, 100, 5));
        l.Track((0, 100), (53, 59), (91, 59), (124, 37), (150, 37), (176, 16));
        l.Track((23, 94), (55, 66), (93, 66), (128, 45), (147, 45), (174, 28));
        l.Block(Road, 37, 0, 3, 81);
        l.Block(Road, 1, 33, 109, 3);
        l.Block(Road, 109, 3, 4, 107);
        l.Block(Road, 39, 93, 59, 3);
        l.Block(Road, 135, 36, 4, 72);
        l.Block(Impassable, 4, 39, 15, 5);
        l.Block(Impassable, 88, 7, 9, 16);
        l.Block(Impassable, 94, 14, 8, 9);
        l.Block(Impassable, 117, 59, 23, 4);
        l.Block(Impassable, 163, 40, 9, 12);
        l.Block(Impassable, 63, 99, 12, 8);
        l.Block(Impassable, 27, 38, 6, 11);
        a.Save([new(16, 22), new(161, 89), new(154, 19), new(44, 89),
                new(74, 18), new(87, 84), new(21, 70), new(114, 44)],
            [new(129, 90), new(53, 64), new(150, 51)], [new(94, 23), new(69, 56)]);
    }

    /// <summary>Unequal basins and a half-silted lock connect the harbour to the sea.</summary>
    private static void LockNine()
    {
        var a = new Arena("LOCK NINE", 144, 144, 509, NoGo);
        var l = a.Land;
        l.Water((2, 141, 27), (32, 112, 16), (62, 107, 13), (95, 127, 10), (109, 148, 14));
        l.Block(DeepWater, 52, 28, 12, 86);
        l.Block(DeepWater, 0, 44, 60, 10);
        l.Block(DeepWater, 63, 58, 51, 12);
        l.Block(DeepWater, 88, 22, 10, 43);
        l.Block(DeepWater, 113, 56, 8, 39);
        l.Block(DeepWater, 19, 78, 8, 25);
        l.Block(DeepWater, 11, 82, 16, 6);
        l.Block(Impassable, 42, 27, 24, 5);
        l.Block(Impassable, 72, 82, 18, 8);
        l.Block(Impassable, 97, 92, 6, 15);
        l.Block(Impassable, 124, 37, 19, 6);
        l.Block(Impassable, 34, 2, 5, 16);
        l.Block(Road, 0, 35, 109, 4);
        l.Block(Road, 80, 1, 3, 102);
        l.Block(Road, 33, 21, 4, 75);
        l.Block(Road, 32, 75, 110, 4);
        l.Track((103, 0), (109, 17), (109, 50), (131, 73), (132, 112), (129, 143));
        l.Track((79, 100), (99, 114), (127, 114));
        l.Block(Impassable, 7, 25, 16, 6);
        l.Block(Impassable, 40, 39, 7, 6);
        l.Block(Impassable, 99, 5, 5, 18);
        l.Block(Impassable, 125, 86, 5, 9);
        l.Block(Impassable, 73, 113, 12, 4);
        l.Block(Impassable, 114, 132, 9, 11);
        a.Save([new(17, 15), new(123, 115), new(124, 22), new(40, 84),
                new(13, 64), new(103, 82), new(64, 15), new(76, 46)],
            [new(40, 65), new(81, 103), new(114, 46)], [new(36, 33), new(136, 69)]);
    }

    /// <summary>A restricted compound set into a bluff overlooks scattered workers' housing.</summary>
    private static void BlackSite()
    {
        var a = new Arena("BLACK SITE", 160, 160, 666, NoGo);
        var l = a.Land;
        l.Ridge((1, 76), (13, 61), (40, 55), (54, 40), (58, 15));
        l.Ridge((101, 144), (83, 127), (79, 112), (43, 98), (26, 100));
        l.Water((156, 17, 16), (135, 38, 6), (152, 62, 11));
        l.Block(Impassable, 62, 39, 5, 33);
        l.Block(Impassable, 62, 39, 29, 6);
        l.Block(Impassable, 105, 39, 9, 12);
        l.Block(Impassable, 110, 50, 4, 40);
        l.Block(Impassable, 72, 84, 40, 7);
        l.Block(Impassable, 82, 54, 11, 16);
        l.Block(Impassable, 4, 121, 34, 6);
        l.Block(Impassable, 126, 111, 6, 30);
        l.Block(Impassable, 130, 111, 21, 5);
        l.Patch(Impassable, (84, 9, 4), (91, 20, 3));
        l.Track((21, 2), (23, 40), (48, 66), (46, 86), (69, 109), (69, 135), (84, 159));
        l.Track((2, 81), (49, 81), (58, 77), (100, 77), (100, 30), (125, 3));
        l.Block(Road, 40, 96, 119, 4);
        l.Block(Road, 117, 36, 4, 122);
        l.Block(Road, 128, 74, 32, 3);
        l.Block(Impassable, 51, 77, 12, 6);
        l.Block(Impassable, 11, 92, 6, 16);
        l.Block(Impassable, 18, 107, 12, 5);
        l.Block(Impassable, 71, 145, 7, 13);
        l.Block(Impassable, 81, 106, 5, 15);
        l.Block(Impassable, 38, 19, 9, 12);
        l.Block(Impassable, 128, 45, 6, 11);
        l.Block(Impassable, 132, 89, 15, 4);
        a.Save([new(23, 20), new(141, 136), new(112, 20), new(50, 129),
                new(26, 82), new(136, 76), new(69, 21), new(98, 111)],
            [new(76, 61), new(99, 74), new(15, 141), new(108, 144)], [new(47, 49), new(82, 102)]);
    }

    /// <summary>A reclaimed shore leaves three industrial piers and a road along the old seawall.</summary>
    private static void EastWharf()
    {
        var a = new Arena("EAST WHARF", 160, 160, 584, NoGo);
        var l = a.Land;
        l.Water((154, 2, 24), (151, 34, 15), (127, 71, 23), (144, 111, 21), (158, 158, 18));
        l.Block(DeepWater, 72, 50, 81, 13);
        l.Block(DeepWater, 99, 44, 13, 61);
        l.Block(DeepWater, 77, 89, 73, 16);
        l.Block(DeepWater, 116, 113, 24, 11);
        l.Block(Open, 97, 30, 43, 14);
        l.Block(Open, 108, 65, 27, 21);
        l.Block(Open, 107, 125, 40, 13);
        l.Block(Impassable, 117, 34, 17, 7);
        l.Block(Impassable, 122, 70, 8, 12);
        l.Block(Impassable, 80, 68, 11, 6);
        l.Block(Impassable, 75, 110, 22, 6);
        l.Block(Impassable, 121, 131, 21, 4);
        l.Block(Impassable, 43, 9, 8, 23);
        l.Block(Impassable, 32, 54, 17, 9);
        l.Block(Impassable, 2, 94, 29, 6);
        l.Block(Impassable, 36, 121, 7, 23);
        l.Block(Impassable, 42, 138, 13, 6);
        l.Ridge((1, 25), (11, 37), (31, 44), (50, 36), (69, 37));
        l.Patch(Impassable, (48, 108, 3), (57, 91, 4));
        l.Block(Road, 65, 0, 4, 160);
        l.Block(Road, 27, 74, 97, 4);
        l.Block(Road, 55, 22, 63, 3);
        l.Block(Road, 74, 125, 69, 4);
        l.Track((0, 78), (26, 78), (31, 109), (63, 126), (87, 128), (109, 145));
        l.Track((19, 0), (26, 20), (17, 53), (26, 78));
        l.Track((59, 39), (73, 43), (86, 56), (89, 82), (108, 109), (103, 126));
        a.Save([new(20, 17), new(108, 140), new(110, 15), new(16, 136),
                new(17, 68), new(84, 83), new(66, 16), new(51, 117)],
            [new(117, 76), new(45, 80), new(76, 134), new(63, 45)], [new(100, 34), new(114, 110)]);
    }

    /// <summary>An abandoned mill blocks the main boulevard. Side streets cut through the yards.</summary>
    private static void OldFoundry()
    {
        var a = new Arena("OLD FOUNDRY", 176, 128, 304, Impassable);
        var l = a.Land;
        l.Water((0, 101, 9), (24, 92, 7), (53, 105, 5), (71, 101, 4), (99, 119, 8), (124, 129, 6));
        l.Block(DeepWater, 73, 74, 9, 29);
        l.Block(DeepWater, 81, 73, 34, 8);
        l.Block(Impassable, 60, 33, 38, 9);
        l.Block(Impassable, 60, 42, 10, 22);
        l.Block(Impassable, 82, 50, 14, 14);
        l.Block(Impassable, 104, 32, 6, 32);
        l.Block(Impassable, 116, 49, 18, 8);
        l.Block(Impassable, 132, 80, 16, 9);
        l.Block(Impassable, 151, 60, 20, 6);
        l.Block(Impassable, 27, 51, 16, 6);
        l.Block(Impassable, 36, 57, 7, 13);
        l.Block(Impassable, 20, 34, 15, 5);
        l.Block(Impassable, 41, 5, 6, 15);
        l.Block(Impassable, 94, 3, 5, 14);
        l.Ridge((143, 2), (143, 20), (152, 33), (166, 35));
        l.Patch(Impassable, (55, 76, 3), (66, 86, 5));
        l.Block(Road, 0, 42, 55, 4);
        l.Block(Road, 53, 20, 3, 56);
        l.Block(Road, 74, 3, 4, 27);
        l.Block(Road, 18, 73, 40, 3);
        l.Block(Road, 43, 24, 85, 4);
        l.Block(Road, 115, 3, 3, 44);
        l.Block(Road, 121, 61, 4, 67);
        l.Track((0, 119), (51, 77), (75, 68), (112, 68), (147, 42), (176, 49));
        l.Track((52, 126), (47, 105), (67, 94), (102, 91), (136, 100), (176, 83));
        a.Save([new(18, 17), new(150, 104), new(124, 21), new(27, 112),
                new(21, 70), new(156, 48), new(71, 15), new(99, 95)],
            [new(74, 54), new(54, 89), new(131, 66), new(49, 36)], [new(98, 68), new(133, 111)]);
    }
}

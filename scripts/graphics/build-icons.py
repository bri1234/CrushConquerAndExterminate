"""Build the game's transparent sidebar and pointer atlases with Pillow."""

from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "assets/graphics/ui"
CACHE = ROOT / "artifacts/ui-work/portraits"
FACTIONS = {"Remnants": "#ffc667", "Ashborn": "#ff8356", "Mechanoids": "#59ecff"}
ICE = "#effaff"
DARK = "#101923"
SIZE = 128


def image():
    """Create one transparent atlas cell."""
    return Image.new("RGBA", (SIZE, SIZE))


def outlined(layer):
    """Add a narrow dark rim for contrast against bright terrain and metal."""
    mask = layer.getchannel("A")
    base = image()
    base.paste("#060b11", mask=mask.filter(ImageFilter.MaxFilter(9)))
    base.alpha_composite(layer)
    return base


def glyph(index, accent, faction=""):
    """Draw industrial pictograms on a 128-unit grid. Lettering is language independent."""
    layer = image()
    pen = ImageDraw.Draw(layer)

    def shape(points, color=ICE):
        pen.polygon(points, fill=color)

    def line(points, width=9, color=ICE):
        pen.line(points, fill=color, width=width, joint="curve")

    def ring(x, y, radius, width=9, color=ICE):
        pen.ellipse((x-radius, y-radius, x+radius, y+radius), outline=color, width=width)

    def arc(radius, start, end, color=ICE):
        pen.arc((64-radius, 64-radius, 64+radius, 64+radius), start, end, color, 10)

    if index == 0:
        for x, dx in [(9, 1), (119, -1)]:
            for y, dy in [(9, 1), (119, -1)]:
                line([(x+dx*28, y), (x, y), (x, y+dy*28)], 7, "#a4ff70")
        return layer
    if index == 1:  # Helmet
        shape([(19,65),(25,40),(42,25),(65,20),(87,26),(101,45),(109,65)])
        shape([(32,69),(45,69),(52,82),(76,82),(83,69),(96,69),(90,93),(75,106),(53,106),(37,93)], accent)
        line([(14,63),(114,63)], 9, accent)
        line([(64,23),(64,48)], 10, DARK)
    elif index == 2:
        pen.rounded_rectangle((14,66,114,100), 17, fill=ICE)
        for x in (34,64,94):
            ring(x,83,10,10,DARK)
        shape([(27,59),(40,34),(75,34),(88,59)], accent)
        line([(72,43),(113,27)], 11, accent)
    elif index in (3,56):
        for x,y in [(25,25),(68,25),(25,68)]:
            pen.rounded_rectangle((x,y,x+35,y+35),6,fill=ICE)
        if index == 3:
            line([(68,86),(107,86)],11,accent)
            line([(87,67),(87,106)],11,accent)
        else:
            ring(87,87,20,10,accent)
    elif index == 4:
        shape([(64,11),(74,34),(76,50),(112,78),(112,89),(74,76),(71,91),
               (83,104),(83,112),(64,106),(45,112),(45,104),(57,91),(54,76),
               (16,89),(16,78),(52,50),(54,34)])
        line([(64,36),(64,77)],9,accent)
    elif index in (5,"base"):
        shape([(20,102),(20,34),(44,34),(44,57),(74,39),(74,57),(107,39),(107,102)])
        pen.rectangle((25,21,39,30), fill=accent)
        for x in (30,58,86):
            pen.rectangle((x,73,x+12,91),fill=DARK)
    elif index == 6:
        shape([(32,61),(41,39),(75,39),(92,61)])
        line([(66,48),(107,21)],12,accent)
        shape([(45,68),(81,68),(91,95),(103,95),(103,106),(24,106),(24,95),(36,95)])
        line([(49,77),(78,77)],7,accent)
    elif index == 7:
        for x, y, w in [(18,25,42),(68,25,42),(18,54,18),(43,54,42),(92,54,18),(18,83,42),(68,83,42)]:
            pen.rectangle((x,y,x+w,y+21),fill=accent if y==54 else ICE)
    elif index == 8:
        for x,y in [(40,79),(88,49)]:
            ring(x,y,24,11)
        line([(40,81),(88,47)],12,accent)
    elif index == 9:
        pen.rounded_rectangle((17,25,111,87),13,fill=ICE)
        shape([(34,81),(34,108),(61,85)])
        for x in (40,64,88):
            ring(x,56,7,8,DARK)
    elif index == 10:
        arc(42, -75, 58, accent)
        arc(42, 105, 238)
        shape([(66,106),(105,103),(84,78)],accent)
        shape([(62,22),(23,25),(44,50)])
    elif index in (11,61,75):
        ring(64,64,46,8)
        ring(64,64,26,6,accent)
        line([(64,64),(95,31)],9,accent)
        ring(46,57,7,8)
        ring(80,82,6,7)
        if index == 75:
            line([(23,23),(105,105)],13,"#ff5948")
    elif index == 57:
        shape([(23,22),(89,22),(105,38),(105,105),(23,105)])
        pen.rectangle((40,22,80,53),fill=DARK)
        pen.rectangle((42,70,86,105),fill=DARK)
        line([(70,26),(70,47)],9,accent)
    elif index in (58,59):
        for x in ([47,81] if index == 58 else [32,64,96]):
            ring(x,46,14,15)
            pen.rounded_rectangle((x-14,67,x+14,99),7,fill=accent)
    elif index == 60:
        line([(30,98),(79,49)],23)
        ring(83,45,26,20)
        shape([(73,14),(73,49),(111,49),(111,14)],(0,0,0,0))
        ring(30,98,6,7,DARK)
    elif index in (62,63):
        for dx in ([0] if index == 62 else [-13,13]):
            line([(49+dx,75),(85+dx,22)],14)
        shape([(17,99),(32,71),(87,71),(107,99)],accent)
    elif index == 64:
        if faction == "Ashborn":
            return glyph("drop","#91ff68")
        if faction == "Mechanoids":
            shape([(48,103),(26,74),(49,47),(48,16),(84,45),(84,28),(104,70),(80,104)],accent)
            shape([(51,102),(63,57),(80,102)])
        else:
            ring(64,64,42,12,accent)
            ring(64,64,21,22)
    elif index == 65:
        line([(26,100),(99,27)],13)
        line([(58,27),(99,27),(99,68)],12,accent)
        line([(26,69),(57,100)],9,accent)
    elif index == 66 and faction != "Mechanoids":
        shape([(65,16),(29,73),(57,73),(49,114),(100,49),(72,49),(92,16)],accent)
    elif index == 67:
        shape([(19,49),(37,49),(57,30),(57,98),(37,79),(19,79)])
        arc(26,-65,65,accent)
        arc(46,-65,65)
    elif index == 68:
        pen.ellipse((16,29,111,80),fill=ICE)
        line([(44,85),(84,85)],9,accent)
        line([(61,87),(61,107)],14)
    elif index == 72:
        for x in (20, 61):
            shape([(x,24),(x+40,64),(x,104),(x,77),(x+13,64),(x,51)],accent if x==61 else ICE)
    elif index == "upgrade":
        for y in (22,61):
            shape([(24,y+31),(64,y),(104,y+31),(104,y+51),(64,y+22),(24,y+51)],
                  accent if y==22 else ICE)
    elif index == 66:
        ring(64,64,44,10,accent)
        ring(64,64,25,11)
    elif index == 73:
        shape([(24,30),(64,17),(104,30),(98,78),(83,97),(64,110),(45,97),(30,78)])
        shape([(64,31),(91,39),(84,75),(64,94)],accent)
    elif index == 74:
        line([(22,64),(106,64)],26)
        line([(64,22),(64,106)],26)
    elif index == 76:
        ring(57,73,36,37)
        line([(73,46),(93,26)],11,accent)
        ring(98,22,11,12,accent)
    elif index == 98:
        shape([(64,14),(109,95),(64,76),(19,95)],"#76caff")
        shape([(34,98),(64,86),(94,98),(64,110)])
    elif index == 99:
        shape([(16,20),(49,43),(79,43),(112,20),(93,76),(64,108),(35,76)],"#ff7648")
        shape([(36,52),(60,64),(54,74)],DARK)
        shape([(92,52),(68,64),(74,74)],DARK)
    elif index == 100:
        ring(64,54,36,15,"#ffdd66")
        line([(93,64),(75,104),(50,104)],13)
    elif index == 110:
        for y in (34,64,94):
            line([(22,y),(106,y)],12,accent if y==64 else ICE)
    elif index == "drop":
        shape([(64,14),(96,68),(94,89),(79,103),(64,107),(49,103),(34,89),(32,68)],accent)
        line([(48,70),(49,82),(60,91)],8,ICE)
    elif index == "drag":
        for i in range(4):
            line([(64,64),(64,22)],10)
            shape([(64,10),(44,34),(84,34)],accent)
            layer = layer.transpose(Image.Transpose.ROTATE_90)
            pen = ImageDraw.Draw(layer)
    elif index == "blocked":
        ring(64,64,46,13,accent)
        line([(34,34),(94,94)],13,accent)
    elif index == "cancel":
        for x in (46,82):
            line([(x,29),(x,99)],19,accent)
    elif index in ("select","move","attack","confirm"):
        for i in range(4):
            if index == "select":
                line([(19,45),(19,19),(45,19)],10,accent)
            elif index == "move":
                shape([(43,15),(64,39),(85,15)],accent)
            else:
                arc(39,10,80,accent)
                line([(64,9),(64,36)],8,ICE)
            layer = layer.transpose(Image.Transpose.ROTATE_90)
            pen = ImageDraw.Draw(layer)
        ring(64,64,6,7)
    else:
        raise ValueError(index)
    return outlined(layer)


def sidebar(faction, accent):
    """Combine production renders, weapon badges and commands in stable catalog order."""
    cells = {}
    for path in CACHE.glob(f"{faction}-*.png"):
        index = int(path.stem.split("-")[1])
        portrait = Image.open(path).convert("RGBA")
        portrait = portrait.crop(portrait.getbbox())
        side = 110
        portrait.thumbnail((side, side), Image.Resampling.LANCZOS)
        cell = image()
        cell.alpha_composite(portrait, ((128-portrait.width)//2, (128-portrait.height)//2))
        cells[index] = outlined(cell)
    for index in [*range(12), *range(56,69), *range(72,77), 98, 99, 100, 110]:
        cells[index] = glyph(index, accent, faction)
    groups = [[0,3,6], [0,2,3,4,5,6,7], range(11)]
    index = 77
    for chassis, weapons in enumerate(groups, 69):
        for weapon in weapons:
            cell = image()
            cell.alpha_composite(cells[chassis].resize((106,106)), (4,20))
            cell.alpha_composite(cells[58+weapon].resize((70,70)), (56,0))
            cells[index] = cell
            index += 1
    required = {*range(44), *range(56,101), *range(107,111)}
    if faction == "Ashborn":
        required.add(111)
    assert required == cells.keys(), required ^ cells.keys()
    atlas = Image.new("RGBA", (16*SIZE,8*SIZE))
    for index, cell in cells.items():
        assert cell.getbbox()
        atlas.paste(cell, (index%16*SIZE, index//16*SIZE))
    atlas.save(ART / "sidebar" / f"{faction}Icons.png")


def pointers():
    """Lay out centered pointers and the confirmation pulse in renderer order."""
    atlas = Image.new("RGBA", (4*SIZE,4*SIZE))
    green, blue, red, gold = "#87ff65", "#60efff", "#ff5543", "#ffcc54"
    for i, (symbol, tint) in enumerate([
        ("drag",blue), ("select",blue), ("move",green), ("attack",red),
        (60,blue), ("drop",gold), ("base",green), ("blocked",red),
        (10,gold), ("upgrade",green), ("cancel",gold), ("confirm",green),
    ]):
        atlas.paste(glyph(symbol,tint), (i%4*SIZE,i//4*SIZE))
    atlas.save(ART / "icons/MapCursors.png")


for name, color in FACTIONS.items():
    sidebar(name,color)
pointers()

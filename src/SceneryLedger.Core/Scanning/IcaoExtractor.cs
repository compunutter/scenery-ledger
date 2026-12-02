using System.Text;
using System.Text.RegularExpressions;
using SceneryLedger.Core.Catalog;

namespace SceneryLedger.Core.Scanning;

public static partial class IcaoExtractor
{
    private static readonly HashSet<string> Denylist = new(
        ("DATA,MAIN,BASE,CORE,MISC,AUTO,TAXI,MARK,EDGE,LAND,ROAD,TREE,CITY,DOOR,GATE,WALL,ROOF,SIGN,LAMP,POLE," +
         "MESH,PROP,ANIM,TEXT,NORM,COMP,SIZE,NAME,PATH,FILE,TRUE,NULL,NODE,ROOT,AREA,ZONE,PARK,EAST,WEST,HIGH," +
         "OPEN,TEST,DEMO,USER,TEMP,LEFT,DOWN,OVER,WITH,FROM,THIS,THAT,INFO,READ,NOTE,HELP,MENU,LIST,ITEM,FONT," +
         "ICON,LOGO,DARK,LITE,BLUE,GREY,GRAY,GOLD,PINK,PLUS,PACK,FREE,FULL,BETA,APRON,HOLD,DOCK,PIER,ROCK,SAND," +
         "SNOW,TOWN,HILL,LAKE,NIGHT,LIGHT,JSON,HTML,HTTP,MSFS,ONLY,COPY,LINK,NONE,AIRP,STAND,CREW,CARS,SHIP,PORT," +
         "HOME,AWAY,NEAR,NEXT,PREV,BACK,FORE,HEAD,TAIL,NOSE,WING,GEAR,FLAP,SLAT,RUDD,ELEV,TRIM,FUEL,WIND,RAIN," +
         "FOG,HAZE,DUST,MIST,CALM,GUST,ATIS,STAR,MACH,ZULU,TIME,DATE,YEAR,RGBA,SPEC,OCCL,MASK,ALBD,EMIS,TILE,GRID," +
         "CELL,JPEG,GAYA,ORBX,FSDT,PMDG,REAL,JUST,SOLO,MKST,ASBO,SIMW,FENX,UK2K,INIT,WORLD,SCEN")
            .Split(','),
        StringComparer.Ordinal);

    private static readonly HashSet<string> Prefixes = new(
        "AG,AN,AY,BG,BI,BK,CY,CZ,DA,DB,DF,DG,DI,DN,DR,DT,DX,EB,ED,EE,EF,EG,EH,EI,EK,EL,EN,EP,ES,ET,EV,EY,FA,FB,FC,FD,FE,FG,FH,FI,FJ,FK,FL,FM,FN,FO,FP,FQ,FS,FT,FV,FW,FX,FY,FZ,GA,GB,GC,GE,GF,GG,GL,GM,GO,GQ,GS,GU,GV,HA,HB,HC,HD,HE,HH,HK,HL,HR,HS,HT,HU,LA,LB,LC,LD,LE,LF,LG,LH,LI,LJ,LK,LL,LM,LN,LO,LP,LQ,LR,LS,LT,LU,LV,LW,LX,LY,LZ,MB,MD,MG,MH,MK,MM,MN,MP,MR,MT,MU,MW,MY,MZ,NC,NF,NI,NL,NS,NT,NV,NW,NZ,OA,OB,OE,OI,OJ,OK,OL,OM,OO,OP,OR,OS,OT,OY,PA,PB,PF,PG,PH,PJ,PK,PL,PM,PO,PP,PT,RC,RJ,RK,RO,RP,SA,SB,SC,SE,SF,SG,SK,SL,SM,SN,SO,SP,SU,SV,SW,SY,TA,TB,TD,TF,TG,TI,TJ,TK,TL,TN,TQ,TR,TT,TU,TV,TX,UA,UB,UC,UD,UG,UK,UL,UM,UN,UO,UR,US,UT,UU,UW,VA,VC,VD,VE,VI,VM,VN,VQ,VR,VT,VV,VY,WA,WI,WM,WP,WR,WS,YB,YM,YP,YS,YW,YY,ZB,ZG,ZH,ZJ,ZL,ZM,ZP,ZS,ZU,ZW,ZY,ZZ"
            .Split(','),
        StringComparer.Ordinal);

    [GeneratedRegex(@"(?<![A-Z])([A-Z]{4})(?![A-Z])", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@"""path""\s*:\s*""([^""]+)""", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex LayoutPathPattern();

    public static IReadOnlyList<string> FromText(string? text, AirportCatalog catalog, bool allowUnknown)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in TokenPattern().Matches(text.ToUpperInvariant()))
        {
            var token = match.Groups[1].Value;
            if (!Accept(token, catalog, allowUnknown) || !seen.Add(token))
                continue;
            found.Add(token);
        }

        return found;
    }

    public static IReadOnlyList<string> FromLayout(string layoutPath, AirportCatalog catalog)
    {
        if (!File.Exists(layoutPath))
            return [];

        var info = new FileInfo(layoutPath);
        if (info.Length > 32 * 1024 * 1024)
            return [];

        string text;
        try
        {
            text = TextFiles.ReadString(layoutPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            return [];
        }

        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var matches = LayoutPathPattern().Matches(text);
        var limit = Math.Min(matches.Count, 20000);
        for (var i = 0; i < limit; i++)
        {
            var path = matches[i].Groups[1].Value.Replace('\\', '/');
            var slash = path.LastIndexOf('/');
            var file = slash >= 0 ? path[(slash + 1)..] : path;
            if (!IsSceneryFile(file))
                continue;

            var directory = slash >= 0 ? path[..slash] : "";
            ConsiderExact(Stem(file), catalog, seen, found);
            foreach (var segment in directory.Split('/', StringSplitOptions.RemoveEmptyEntries))
                ConsiderExact(segment.ToUpperInvariant(), catalog, seen, found);
        }

        return found;
    }

    private static string Stem(string file)
    {
        var name = file.ToUpperInvariant();
        var dot = name.IndexOf('.');
        return dot >= 0 ? name[..dot] : name;
    }

    private static bool IsSceneryFile(string file)
    {
        var extension = Path.GetExtension(file);
        if (extension.Length == 0)
            return true;
        return extension.Equals(".bgl", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".xml", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".gltf", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".glb", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".spb", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bin", StringComparison.OrdinalIgnoreCase);
    }

    private static void ConsiderExact(string piece, AirportCatalog catalog, HashSet<string> seen, List<string> found)
    {
        if (piece.Length == 4)
            TryAdd(piece, catalog, seen, found, allowUnknown: false);
    }

    private static void TryAdd(string token, AirportCatalog catalog, HashSet<string> seen, List<string> found, bool allowUnknown)
    {
        if (!Accept(token, catalog, allowUnknown) || !seen.Add(token))
            return;
        found.Add(token);
    }

    private static bool Accept(string token, AirportCatalog catalog, bool allowUnknown)
    {
        if (catalog.Contains(token))
            return true;
        if (!allowUnknown || Denylist.Contains(token))
            return false;
        if (token[0] == 'K')
            return true;
        return Prefixes.Contains(token[..2]);
    }
}

using System.Text.RegularExpressions;

namespace CrashCade.Game;

public enum Language
{
    Norwegian,
    English,
}

/// <summary>
/// The game's text in Norwegian (the source language) and English. The Norwegian text is the key:
/// <c>Loc.T("Bli med")</c> gives "Join" in English. <see cref="F"/> formats, and messages that arrive already
/// filled in (from the network code, UPnP and so on) are matched against the format strings, so
/// "Port 7777 er åpnet …" still translates.
/// </summary>
public static class Loc
{
    public static Language Language { get; set; } = Language.Norwegian;

    public static bool English => Language == Language.English;

    /// <summary>
    /// The language for a saved choice ("no" / "en"), or, without one, the computer's: Norwegian (bokmål,
    /// nynorsk) gives Norwegian, anything else English.
    /// </summary>
    public static Language FromSetting(string? code) => code switch
    {
        "en" => Language.English,
        "no" => Language.Norwegian,
        _ => Godot.OS.GetLocaleLanguage() is "nb" or "nn" or "no" ? Language.Norwegian : Language.English,
    };

    public static string T(string norwegian)
    {
        if (!English || string.IsNullOrEmpty(norwegian)) return norwegian;
        if (Table.TryGetValue(norwegian, out string? english)) return english;

        // Several lines (e.g. host info): translate each.
        if (norwegian.Contains('\n')) return string.Join("\n", norwegian.Split('\n').Select(T));

        foreach ((Regex pattern, string format) in Templates.Value)
        {
            Match m = pattern.Match(norwegian);
            if (!m.Success) continue;
            object[] args = m.Groups.Cast<Group>().Skip(1).Select(g => (object)T(g.Value)).ToArray();
            return string.Format(format, args);
        }

        return norwegian;
    }

    /// <summary>Translates a format string, then fills it in.</summary>
    public static string F(string norwegianFormat, params object[] args) => string.Format(T(norwegianFormat), args);

    /// <summary>"3. PLASS!" / "3RD PLACE!"</summary>
    public static string Place(int position)
    {
        if (!English) return $"{position}. PLASS!";
        string suffix = (position % 100) is >= 11 and <= 13 ? "TH" : (position % 10) switch { 1 => "ST", 2 => "ND", 3 => "RD", _ => "TH" };
        return $"{position}{suffix} PLACE!";
    }

    private static readonly string[] EnglishBotNames =
    [
        "Turbo-Tina", "Tyre-Tyler", "Crash-Cathy", "Slide-Sam", "Brake-Betty", "Gas-Gary", "Rally-Rita",
    ];

    /// <summary>The default name of bot <paramref name="index"/> in the current language.</summary>
    public static string DefaultBotName(int index) =>
        English ? EnglishBotNames[index % EnglishBotNames.Length] : CrashCade.Net.BotRoster.DefaultNames[index % CrashCade.Net.BotRoster.DefaultNames.Length];

    /// <summary>Picks the singular or plural text: <c>Loc.Count(n, "spant 1 bil", "spant {0} biler")</c>.</summary>
    public static string Count(int n, string one, string many) => n == 1 ? T(one) : F(many, n);

    private static readonly Lazy<List<(Regex, string)>> Templates = new(() => Table
        .Where(kv => kv.Key.Contains('{'))
        .Select(kv => (new Regex("^" + Regex.Replace(Regex.Escape(kv.Key), @"\\\{\d+(:[^}]*)?}", "(.+?)") + "$", RegexOptions.Singleline), kv.Value))
        .ToList());

    private static readonly Dictionary<string, string> Table = new()
    {
        // Main menu
        ["Kaosracing i lekerommet!"] = "Chaos racing in the playroom!",
        ["Spill og musikk av Kjell Arne Brudvik"] = "Game and music by Kjell Arne Brudvik",
        ["Navn"] = "Name",
        ["Hva skal de andre se?"] = "What should the others see?",
        ["Spill mot bots"] = "Play against bots",
        ["Host spill"] = "Host game",
        ["Romkode eller IP-adresse"] = "Room code or IP address",
        ["Bli med"] = "Join",
        ["Innstillinger"] = "Settings",
        ["Avslutt"] = "Quit",
        ["Spiller"] = "Player",
        ["Steam: innlogget som {0}. Romkoder og invitasjoner er på."] = "Steam: signed in as {0}. Room codes and invites are on.",
        ["Uten Steam: bare direkte IP. {0}"] = "Without Steam: direct IP only. {0}",
        ["Skriv adressen som 192.168.1.20 eller 192.168.1.20:7777."] = "Write the address like 192.168.1.20 or 192.168.1.20:7777.",
        ["Romkoder krever Steam. {0}"] = "Room codes need Steam. {0}",
        ["Leter etter rom {0} …"] = "Looking for room {0} …",
        ["Blir med i rommet via Steam …"] = "Joining the room via Steam …",
        ["Det er ditt eget rom. Romkoden er for vennene dine."] = "That's your own room. The room code is for your friends.",
        ["Kobler til hosten via Steam …"] = "Connecting to the host via Steam …",
        ["Kunne ikke koble til: {0}"] = "Could not connect: {0}",
        ["Mistet forbindelsen."] = "Lost the connection.",

        // Lobby and hosting
        ["Lobby"] = "Lobby",
        ["Kobler til …"] = "Connecting …",
        ["Kopier"] = "Copy",
        ["Inviter venner"] = "Invite friends",
        ["Fyll opp med bots til 4 biler"] = "Fill up with bots to 4 cars",
        ["Forlat (Esc)"] = "Leave (Esc)",
        ["Romkode: {0}"] = "Room code: {0}",
        ["klar"] = "ready",
        ["venter"] = "waiting",
        ["(deg)"] = "(you)",
        ["Ikke klar likevel"] = "Not ready after all",
        ["Klar! (Enter)"] = "Ready! (Enter)",
        ["Et løp pågår. Du blir med i neste."] = "A race is on. You'll join the next one.",
        ["Løpet starter når alle er klare."] = "The race starts when everyone is ready.",
        ["Direkte IP er av: {0}"] = "Direct IP is off: {0}",
        ["Lager Steam-rom …"] = "Creating a Steam room …",
        ["Direkte IP (reserve): port {0}, samme nettverk: {1}"] = "Direct IP (fallback): port {0}, same network: {1}",
        ["Prøver å åpne porten i ruteren (UPnP) …"] = "Trying to open the port in the router (UPnP) …",
        ["Ruteren støtter ikke UPnP. Venner utenfor ditt nettverk når deg bare med portvideresending (Steam kommer)."] = "The router doesn't support UPnP. Friends outside your network can only reach you with port forwarding (or Steam).",
        ["Ruteren nektet å åpne porten (UPnP). Venner utenfor ditt nettverk når deg ikke ennå."] = "The router refused to open the port (UPnP). Friends outside your network can't reach you yet.",
        ["Port {0} er åpnet. Venner over internett kan bli med på {1}"] = "Port {0} is open. Friends over the internet can join at {1}",
        ["UPnP feilet: {0}"] = "UPnP failed: {0}",
        ["Du hoster: endringer gjelder alle, fra neste løp."] = "You're hosting: changes apply to everyone from the next race.",

        // Messages from the network code
        ["Fikk ikke kontakt med hosten. Sjekk adressen, og at porten er åpen."] = "Couldn't reach the host. Check the address, and that the port is open.",
        ["Mistet forbindelsen til hosten (tidsavbrudd)."] = "Lost the connection to the host (timed out).",
        ["Hosten avviste tilkoblingen (fullt, eller annen versjon av spillet)."] = "The host turned the connection down (full, or a different version of the game).",
        ["Hosten avsluttet spillet."] = "The host ended the game.",
        ["Frakoblet."] = "Disconnected.",
        ["Frakoblet ({0})."] = "Disconnected ({0}).",
        ["Frakoblet av hosten."] = "Disconnected by the host.",
        ["Kunne ikke lytte på UDP-port {0}. Er den i bruk av et annet program?"] = "Couldn't listen on UDP port {0}. Is another program using it?",
        ["Hosten har en annen versjon av spillet (protokoll {0}, du har {1})."] = "The host has a different version of the game (protocol {0}, you have {1}).",

        // HUD
        ["{0} KM/T"] = "{0} KM/H",
        ["AV {0}"] = "OF {0}",
        ["RUNDE {0}/{1}"] = "LAP {0}/{1}",
        ["{0}   Beste: {1}"] = "{0}   Best: {1}",
        ["{0}: bruk"] = "{0}: use",
        ["SLIPSTRØM"] = "SLIPSTREAM",
        ["KLINKEKULER"] = "MARBLES",
        ["SÅPEBOBLE"] = "SOAP BUBBLE",
        ["SMØRKLATT"] = "BUTTER",
        ["GUMMIBALL"] = "RUBBER BALL",
        ["BOBLE"] = "BUBBLE",
        ["SMØR"] = "BUTTER",
        ["BALL"] = "BALL",
        ["BOBLE!"] = "BUBBLE!",
        ["SMØR!"] = "BUTTER!",
        ["PLOPP!"] = "POP!",
        ["KULER og SMØR: slipp bak deg, så sklir de andre"] = "MARBLES and BUTTER: drop behind you to make others slide",
        ["BALL: ruller fram og treffer bilen foran"] = "BALL: rolls ahead and hits the car in front",
        ["BOBLE: tåler ett smell"] = "BUBBLE: takes one knock for you",
        ["TURBO: full fart!   JOKER: dobbelt poeng"] = "TURBO: full speed!   JOKER: double points",
        ["Bil:"] = "Car:",
        ["Rød"] = "Red",
        ["Blå"] = "Blue",
        ["Grønn"] = "Green",
        ["Gul"] = "Yellow",
        ["Lilla"] = "Purple",
        ["Turkis"] = "Teal",
        ["Rosa"] = "Pink",
        ["Hvit"] = "White",
        ["Ingen lue"] = "No hat",
        ["Caps"] = "Cap",
        ["Flosshatt"] = "Top hat",
        ["Kokkelue"] = "Chef's hat",
        ["Cowboyhatt"] = "Cowboy hat",
        ["Krone"] = "Crown",
        ["Propellcaps"] = "Propeller cap",
        ["Vikinghjelm"] = "Viking helmet",
        ["Bursdagshatt"] = "Party hat",
        ["FJÆRSPRETT"] = "SPRING",
        ["TURBO!"] = "TURBO!",
        ["MEDVIND +{0} %"] = "TAILWIND +{0} %",
        ["RESULTATER"] = "RESULTS",
        ["LEKEROMMET"] = "THE PLAYROOM",
        ["KJØKKENET"] = "THE KITCHEN",
        ["Gjør deg klar!"] = "Get ready!",
        ["KJØR!"] = "GO!",
        ["SEIER!"] = "VICTORY!",
        ["Venter på de andre … {0}"] = "Waiting for the others … {0}",
        ["Løpet avsluttes om {0}!"] = "The race ends in {0}!",
        ["SISTE RUNDE!"] = "FINAL LAP!",
        ["{0} gass   {1} brems   {2}/{3} styr   {4} drift (eller brems + sving)   {5} bruk gave\n{6} tilbake på banen   M musikk   F3 FPS   Esc pause   •   Håndkontroller: RT/LT, venstre stikke, RB drift, X gave, Start pause"] =
            "{0} throttle   {1} brake   {2}/{3} steer   {4} drift (or brake + steer)   {5} use gift\n{6} back on track   M music   F3 FPS   Esc pause   •   Gamepad: RT/LT, left stick, RB drift, X gift, Start pause",
        ["{0} FPS  ·  tregeste bilde {1} ms{2}"] = "{0} FPS  ·  slowest frame {1} ms{2}",

        // Awards
        ["Dultekongen"] = "Bump King",
        ["Uheldigste sjåfør"] = "Unluckiest Driver",
        ["Kamikaze"] = "Kamikaze",
        ["spant 1 bil"] = "spun 1 car",
        ["spant {0} biler"] = "spun {0} cars",
        ["spant rundt 1 gang"] = "spun out once",
        ["spant rundt {0} ganger"] = "spun out {0} times",
        ["1 front mot front"] = "1 head-on",
        ["{0} front mot front"] = "{0} head-ons",

        // In the world
        ["SPRETT!"] = "SPRING!",
        ["KRASJ!"] = "CRASH!",
        ["JIPPI!"] = "WOOHOO!",
        ["SLIPSTRØM!"] = "SLIPSTREAM!",
        ["EVENTYR"] = "STORIES",

        // Settings
        ["INNSTILLINGER"] = "SETTINGS",
        ["Generelt"] = "General",
        ["Lyd"] = "Sound",
        ["Skjerm"] = "Display",
        ["Kontroller"] = "Controls",
        ["Språk"] = "Language",
        ["Vis FPS"] = "Show FPS",
        ["Kameraristing ved smell"] = "Camera shake on crashes",
        ["Musikk"] = "Music",
        ["Musikkvolum"] = "Music volume",
        ["Lydeffekter"] = "Sound effects",
        ["Hovedvolum"] = "Master volume",
        ["Fullskjerm"] = "Fullscreen",
        ["Oppløsning (i vindu)"] = "Resolution (windowed)",
        ["Vertikal synk (VSync)"] = "Vertical sync (VSync)",
        ["Handling"] = "Action",
        ["Tast"] = "Key",
        ["Alternativ"] = "Alternative",
        ["Gass"] = "Throttle",
        ["Brems / rygg"] = "Brake / reverse",
        ["Styr venstre"] = "Steer left",
        ["Styr høyre"] = "Steer right",
        ["Drift"] = "Drift",
        ["Bruk gave"] = "Use gift",
        ["Tilbake på banen"] = "Back on track",
        ["Trykk en tast …"] = "Press a key …",
        ["(ingen)"] = "(none)",
        ["Standardtaster"] = "Default keys",
        ["Klikk en tast for å endre den. Esc avbryter, Delete fjerner."] = "Click a key to change it. Esc cancels, Delete clears.",
        ["Håndkontroller: RT gass, LT brems, venstre stikke styr, RB drift, X gave, Back tilbake på banen."] = "Gamepad: RT throttle, LT brake, left stick steer, RB drift, X gift, Back back on track.",
        ["Lukk (Esc)"] = "Close (Esc)",
        ["PÅ"] = "ON",
        ["Til menyen"] = "To the menu",
        ["Omkamp"] = "Rematch",
        ["Nytt mesterskap"] = "New championship",
        ["Neste løp ({0} av {1})"] = "Next race ({0} of {1})",
        ["Klar! ({0}/{1})"] = "Ready! ({0}/{1})",
        ["Venter ({0}/{1})"] = "Waiting ({0}/{1})",
        ["Tab / piltaster flytter   ·   Enter velger"] = "Tab / arrow keys move   ·   Enter selects",
        ["Tab / piltaster: flytt   ·   Enter: velg   ·   PgUp / PgDn: bytt fane   ·   Esc: lukk"] = "Tab / arrow keys: move   ·   Enter: select   ·   PgUp / PgDn: switch tab   ·   Esc: close",
        ["Menyene: Tab eller piltaster flytter, Enter velger, Esc går tilbake"] = "Menus: Tab or arrow keys move, Enter selects, Esc goes back",
        ["PAUSE"] = "PAUSED",
        ["Løpet fortsetter for de andre."] = "The race goes on for the others.",
        ["Fortsett"] = "Continue",
        ["Forlat løpet"] = "Leave the race",
        ["Vil du forlate løpet?"] = "Leave the race?",
        ["Nei, kjør videre"] = "No, keep racing",
        ["Ja, forlat"] = "Yes, leave",
        ["Slik spiller du"] = "How to play",
        ["SLIK SPILLER DU"] = "HOW TO PLAY",
        ["Kjør!"] = "Let's go!",
        ["Kjøring"] = "Driving",
        ["Brems og rygg"] = "Brake and reverse",
        ["Sving til venstre"] = "Turn left",
        ["Sving til høyre"] = "Turn right",
        ["Hold inne i svingen: bilen sklir rundt. Slipp: ekstra fart!"] = "Hold in a corner: the car slides round. Let go: extra speed!",
        ["Bruk gaven"] = "Use the gift",
        ["Pause"] = "Pause",
        ["Håndkontroller: RT gass · LT brems · stikke styr · RB skli · X gave · Start pause"] = "Gamepad: RT throttle · LT brake · stick steer · RB slide · X gift · Start pause",
        ["Kjør gjennom en gaveeske. Trykk {0} for å bruke gaven."] = "Drive through a gift box. Press {0} to use the gift.",
        ["KLINKEKULER: andre spinner på dem"] = "MARBLES: others spin on them",
        ["FJÆR: hopp over biler"] = "SPRING: jump over cars",
        ["TURBO: full fart!"] = "TURBO: full speed!",
        ["JOKER: dobbelt poeng i løpet"] = "JOKER: double points this race",
        ["Gule piler gir fart"] = "Yellow arrows give speed",
        ["Boka er en hoppbakke"] = "The book is a jump",
        ["Blinker lysene? Vent på toget!"] = "Lights flashing? Wait for the train!",
        ["Pass deg for ballen!"] = "Watch out for the ball!",
        ["Du får poeng for plassen din, for hopp, gaver og for å dulte andre."] = "You score for your place, for jumps, gifts and for bumping others.",
        ["Ligger du bak, får du hjelp til å ta igjen de andre."] = "If you're behind, you get help to catch up.",
        ["Spill"] = "Play",
        ["Spill med venner"] = "Play with friends",
        ["Banen"] = "The track",
        ["{0} gass   ·   {1} brems og rygg   ·   {2}/{3} styr"] = "{0} throttle   ·   {1} brake and reverse   ·   {2}/{3} steer",
        ["Hold {0} i en sving for å drifte. Slipp for boost: jo lenger drift, jo større boost!"] = "Hold {0} in a corner to drift. Let go for a boost: the longer the drift, the bigger the boost!",
        ["{0}: tilbake på banen hvis du står fast"] = "{0}: back on the track if you get stuck",
        ["Håndkontroller: RT gass · LT brems · stikke styr · RB drift · X gave · Start pause"] = "Gamepad: RT throttle · LT brake · stick steer · RB drift · X gift · Start pause",
        ["Kjør gjennom gaveeskene, og trykk {0} for å bruke gaven:"] = "Drive through the gift boxes, and press {0} to use the gift:",
        ["KLINKEKULER: slipp dem bak deg, så spinner de som kjører på dem"] = "MARBLES: drop them behind you, and whoever drives into them spins",
        ["FJÆRSPRETT: hopp over biler og hindringer"] = "SPRING: jump over cars and obstacles",
        ["TURBO: full fart framover!"] = "TURBO: full speed ahead!",
        ["JOKER: alle poengene dine i løpet teller dobbelt"] = "JOKER: all your points in the race count double",
        ["Gule piler på veien gir boost"] = "Yellow arrows on the road give a boost",
        ["Boka er en hopprampe"] = "The book is a jump ramp",
        ["Byggeklossene slipper bare én bil gjennom om gangen"] = "The toy blocks only let one car through at a time",
        ["Blinker lysene ved togbanen? Vent på toget!"] = "Lights flashing at the railway? Wait for the train!",
        ["Pass deg for den store ballen!"] = "Watch out for the big ball!",
        ["Seier gir 10 poeng, men du får også poeng for å dulte andre rundt, hoppe, plukke gaver og kjøre fint."] = "A win gives 10 points, but you also score for spinning others, jumping, grabbing gifts and driving well.",
        ["Flest poeng vinner, ikke nødvendigvis den som kommer først!"] = "Most points wins, not necessarily the first one over the line!",
        ["Ligger du bak, får du medvind og bedre gaver, så du kan ta igjen de andre."] = "If you're behind, you get a tailwind and better gifts, so you can catch up.",
        ["v{0}  ·  protokoll {1}"] = "v{0}  ·  protocol {1}",
        ["Bane: {3}   ·   Bots: {0}   ·   Innhenting: {1}   ·   Løp: {2}"] = "Track: {3}   ·   Bots: {0}   ·   Catch-up: {1}   ·   Races: {2}",
        ["Bane:"] = "Track:",
        ["Lekerommet"] = "The Playroom",
        ["Kjøkkenet"] = "The Kitchen",
        ["Tilfeldig lekerom"] = "Random playroom",
        ["Tilfeldig kjøkken"] = "Random kitchen",
        ["Banekode"] = "Track code",
        ["Ny"] = "New",
        ["En ny tilfeldig bane"] = "A new random track",
        ["Lagre banen"] = "Save the track",
        ["Lagrede"] = "Saved",
        ["Lagret"] = "Saved",
        ["Baner du har lagret"] = "Tracks you have saved",
        ["{0} (neste: {1})"] = "{0} (next: {1})",
        ["Bane {0} – gjør deg klar!"] = "Track {0} – get ready!",
        ["Lagret: {0}"] = "Saved: {0}",
        ["★ Lagre {0}"] = "★ Save {0}",
        ["PLASK!"] = "SPLASH!",
        ["BOOST"] = "BOOST",
        ["KM/T"] = "KM/H",
        ["BOOST +{0}!"] = "BOOST +{0}!",
        ["(FULLT)"] = "(FULL)",
        ["BOOSTLAGERET ER FULLT!"] = "BOOSTS FULL!",
        ["BOOST  ·  {0} / LB"] = "BOOST  ·  {0} / LB",
        ["GAVER  ·  {0} / X"] = "GIFTS  ·  {0} / X",
        ["GAVELAGERET ER FULLT!"] = "GIFTS FULL!",
        ["KULER"] = "MARBLES",
        ["FJÆR"] = "SPRING",
        ["JOKER"] = "JOKER",
        ["TURBO"] = "TURBO",
        ["Du kan ha tre gaver. Den til venstre brukes først."] = "You can carry three gifts. The one on the left goes first.",
        ["{0} gass   {1} brems   {2}/{3} styr   {4} drift   {7} boost   {5} gave   {6} tilbake på banen   Esc pause\nHåndkontroller: RT gass · LT brems · stikke styr · RB drift · LB boost · X gave · Start pause"] =
            "{0} throttle   {1} brake   {2}/{3} steer   {4} drift   {7} boost   {5} gift   {6} back on track   Esc pause\nGamepad: RT throttle · LT brake · stick steer · RB drift · LB boost · X gift · Start pause",
        ["Fyr av en lagret boost (maks 3)"] = "Fire a stored boost (max 3)",
        ["Hold inne i svingen: bilen sklir rundt. Slipp: du får en boost!"] = "Hold in a corner: the car slides round. Let go: you get a boost!",
        ["Håndkontroller: RT gass · LT brems · stikke styr · RB skli · LB boost · X gave · Start pause"] = "Gamepad: RT throttle · LT brake · stick steer · RB slide · LB boost · X gift · Start pause",
        ["Fyr av boost"] = "Fire boost",
        ["Kjøkkenet: hold deg på linjalen over spagettien!"] = "The Kitchen: stay on the ruler over the spaghetti!",
        ["Smør er glatt, sirup og rivjern bremser"] = "Butter is slippery, syrup and graters slow you down",
        ["Bots"] = "Bots",
        ["Bots:"] = "Bots:",
        ["Innhenting:"] = "Catch-up:",
        ["Løp:"] = "Races:",
        ["JOKER!"] = "JOKER!",
        ["JOKER x2"] = "JOKER x2",
        ["★ {0} POENG"] = "★ {0} POINTS",
        ["Joker igjen om {0} løp"] = "Joker again in {0} races",
        ["Tid"] = "Time",
        ["Poeng"] = "Points",
        ["Totalt"] = "Total",
        ["Løp {0} av {1}"] = "Race {0} of {1}",
        ["MESTER: {0}!"] = "CHAMPION: {0}!",
        ["Plassering"] = "Position",
        ["Dult"] = "Spins",
        ["Gaver"] = "Gifts",
        ["Hopp"] = "Jumps",
        ["Boost"] = "Boosts",
        ["Slipstrøm"] = "Slipstream",
        ["Over bil"] = "Fly-overs",
        ["Ren runde"] = "Clean laps",
        ["Comeback"] = "Comeback",
        ["Ikke i mål: halve stilpoeng"] = "Didn't finish: half style points",
        ["Litt"] = "Little",
        ["Mye"] = "A lot",
        ["Lett"] = "Easy",
        ["Normal"] = "Normal",
        ["Vanskelig"] = "Hard",
        ["Gi botene egne navn. Tomt felt gir standardnavnet. Når du hoster, ser alle navnene du velger."] = "Give the bots your own names. Leave a field empty for the default name. When you host, everyone sees the names you choose.",
        ["Bot {0}"] = "Bot {0}",
        ["AV"] = "OFF",
        ["Av"] = "Off",
        ["★ Trofeer"] = "★ Trophies",
        ["Titler og hatter du kan låse opp"] = "Titles and hats you can unlock",
        ["Hvor mange biler i løpet (bots fyller opp)"] = "How many cars in the race (bots fill up)",
        ["Bare meg"] = "Just me",
        ["{0} biler"] = "{0} cars",
        ["{0} (låst)"] = "{0} (locked)",
        ["Navn  ·  «{0}»"] = "Name  ·  “{0}”",
        ["Biler: {0}"] = "Cars: {0}",
        ["Laurbærkrans"] = "Laurel wreath",
        ["Dørslag"] = "Colander",
        ["Pokal"] = "Trophy cup",
        ["Eggeskall"] = "Eggshell",
        ["Seierherre"] = "Victor",
        ["Vinn et løp"] = "Win a race",
        ["Mester"] = "Champion",
        ["Vinn et mesterskap"] = "Win a championship",
        ["Spagettidykker"] = "Spaghetti Diver",
        ["Fall ned i spagettien {0} ganger"] = "Fall into the spaghetti {0} times",
        ["Eggehode"] = "Egghead",
        ["Få det råtne egget {0} ganger"] = "Get the rotten egg {0} times",
        ["Pallfast"] = "Podium Regular",
        ["Kom på pallen {0} ganger"] = "Make the podium {0} times",
        ["Kaskadør"] = "Stunt Driver",
        ["Hopp {0} ganger"] = "Jump {0} times",
        ["Dultekonge"] = "Bump King",
        ["Spinn {0} biler"] = "Spin {0} cars",
        ["Smørfot"] = "Butterfingers",
        ["Skli på smør {0} ganger"] = "Slide on butter {0} times",
        ["Omelett"] = "Omelette",
        ["Knus {0} egg på kjøkkenet"] = "Crack {0} eggs in the kitchen",
        ["Veteran"] = "Veteran",
        ["Kjør {0} løp"] = "Drive {0} races",
        ["TROFEER"] = "TROPHIES",
        ["{0} av {1} trofeer  ·  {2} løp  ·  {3} seiere"] = "{0} of {1} trophies  ·  {2} races  ·  {3} wins",
        ["låser opp: {0}"] = "unlocks: {0}",
        ["Klart!"] = "Done!",
        ["LURT!"] = "FOOLED!",
        ["KNAS!"] = "CRACK!",
        ["TROFÉ: {0}!"] = "TROPHY: {0}!",
        ["Nytt trofé: {0}!"] = "New trophy: {0}!",
        ["Du har låst opp: {0}"] = "You unlocked: {0}",
        ["BANEREKORD! {0}"] = "TRACK RECORD! {0}",
        ["Rekord: {0}"] = "Record: {0}",
        ["Du kom sist: du kjører med det råtne egget!"] = "You came last: you drive with the rotten egg!",
        ["Råttent egg neste løp: {0}"] = "Rotten egg next race: {0}",
        ["«« MOTVIND -{0} %"] = "«« HEADWIND -{0} %",
        ["»» MEDVIND +{0} %"] = "»» TAILWIND +{0} %",
        ["Neste gave: TURBO"] = "Next gift: TURBO",
        ["FALSK GAVE"] = "FAKE GIFT",
        ["FALSK"] = "FAKE",
        ["FALSK GAVE: slipp den bak deg. Den som kjører på, spinner!"] = "FAKE GIFT: drop it behind you. Whoever hits it spins!",
        ["Egget på kjøkkenet knuses: pass deg for plommen!"] = "The egg in the kitchen cracks: watch out for the yolk!",
        ["Kom du sist, kjører du med det råtne egget neste løp."] = "Come last and you drive with the rotten egg next race.",
    };
}

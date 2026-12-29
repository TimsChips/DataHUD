using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// Real names of known games, by their program. The only names that are ever put in a shared report: a program that isn't here is "other game".
public static class Titles
{
    public const string Other = "other game";
    static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RuneLite"] = "Old School RuneScape", ["osclient"] = "Old School RuneScape", ["rs2client"] = "RuneScape", ["Wow"] = "World of Warcraft", ["WowClassic"] = "World of Warcraft Classic", ["ffxiv_dx11"] = "Final Fantasy XIV", ["Gw2-64"] = "Guild Wars 2", ["swtor"] = "Star Wars: The Old Republic", ["Terraria"] = "Terraria",
        ["League of Legends"] = "League of Legends", ["RocketLeague"] = "Rocket League", ["FortniteClient-Win64-Shipping"] = "Fortnite", ["EscapeFromTarkov"] = "Escape from Tarkov", ["valheim"] = "Valheim", ["ArmaReforgerSteam"] = "Arma Reforger", ["PathOfExile"] = "Path of Exile", ["PathOfExileSteam"] = "Path of Exile", ["RobloxPlayerBeta"] = "Roblox",
        ["enshrouded"] = "Enshrouded", ["SlayTheSpire2"] = "Slay the Spire 2", ["VRising"] = "V Rising", ["HuntGame"] = "Hunt: Showdown", ["PEAK"] = "PEAK", ["REPO"] = "R.E.P.O.", ["Phasmophobia"] = "Phasmophobia", ["ConanSandbox-Win64-Shipping"] = "Conan Exiles", ["InsurgencyClient-Win64-Shipping"] = "Insurgency: Sandstorm",
        ["VALORANT-Win64-Shipping"] = "Valorant", ["Marvel-Win64-Shipping"] = "Marvel Rivals", ["r5apex"] = "Apex Legends", ["r5apex_dx12"] = "Apex Legends", ["cs2"] = "Counter-Strike 2", ["Overwatch"] = "Overwatch", ["helldivers2"] = "Helldivers 2", ["eldenring"] = "Elden Ring", ["nightreign"] = "Elden Ring Nightreign", ["RGame-Win64-Shipping"] = "Abyssus", ["Borderlands4"] = "Borderlands 4",
        ["dota2"] = "Dota 2", ["destiny2"] = "Destiny 2", ["Warframe.x64"] = "Warframe", ["Diablo IV"] = "Diablo IV", ["RainbowSix"] = "Rainbow Six Siege", ["TslGame"] = "PUBG: Battlegrounds", ["RustClient"] = "Rust", ["DayZ_x64"] = "DayZ", ["GTA5"] = "Grand Theft Auto V", ["RDR2"] = "Red Dead Redemption 2", ["SoTGame"] = "Sea of Thieves",
        ["DeadByDaylight-Win64-Shipping"] = "Dead by Daylight", ["Palworld-Win64-Shipping"] = "Palworld", ["FSD-Win64-Shipping"] = "Deep Rock Galactic", ["Lethal Company"] = "Lethal Company", ["Among Us"] = "Among Us", ["FactoryGameSteam-Win64-Shipping"] = "Satisfactory", ["bg3"] = "Baldur's Gate 3", ["bg3_dx11"] = "Baldur's Gate 3",
        ["TESV"] = "Skyrim", ["SkyrimSE"] = "Skyrim", ["SkyrimVR"] = "Skyrim VR", ["Oblivion"] = "Oblivion", ["Fallout3"] = "Fallout 3", ["FalloutNV"] = "Fallout: New Vegas", ["Fallout4"] = "Fallout 4", ["Starfield"] = "Starfield", ["witcher3"] = "The Witcher 3", ["Cyberpunk2077"] = "Cyberpunk 2077", ["HogwartsLegacy"] = "Hogwarts Legacy",
        ["hollow_knight"] = "Hollow Knight", ["Hollow Knight Silksong"] = "Hollow Knight: Silksong", ["Hades"] = "Hades", ["Hades2"] = "Hades II", ["Balatro"] = "Balatro",
    };
    public static string Of(string app) => Names.TryGetValue(app, out var n) ? n : Other;
    public static IEnumerable<string> All => Names.Values.Distinct().OrderBy(n => n, StringComparer.Ordinal);
}

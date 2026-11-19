using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Cvars;

namespace YccAdmin;

// Oyuncu giriş-çıkış kaydı (sunucu sahibi 2026-11-19: "aylık yıllık kaç oyuncu girdiğini takip edeyim").
// Her bağlantı ycc_giris tablosuna bir satır: hangi sunucu (port), SteamID, isim, giriş ve çıkış zamanı. IP tutulmaz.
// Harita değişince oyuncular yeniden "bağlanıyor" gibi görünür; oturum SteamID'ye göre tutulduğu için ikinci kez sayılmaz.
public partial class YccAdmin
{
    private readonly Dictionary<ulong, long> _oturum = new();   // SteamID → açık satırın id'si (veritabanı yazınca dolar)
    private readonly HashSet<ulong> _bekleyen = new();          // satırı henüz yazılmamış girişler
    private int _port;

    private void GirisKur(bool hotReload)
    {
        if (!Config.GirisKaydi) return;
        _port = ConVar.Find("hostport")?.GetPrimitiveValue<int>() ?? 0;
        var port = _port;
        Arka("giriş tablosu", async () =>
        {
            await _db.GirisKur(port);
            if (hotReload) Server.NextFrame(() => { foreach (var p in Utilities.GetPlayers().Where(Gercek)) GirisAc(p); });
        });

        RegisterEventHandler<EventPlayerConnectFull>((e, _) =>
        {
            if (Gercek(e.Userid)) GirisAc(e.Userid!);
            return HookResult.Continue;
        });
        RegisterEventHandler<EventPlayerDisconnect>((e, _) =>
        {
            if (e.Userid is { IsBot: false } p && p.SteamID != 0) GirisKapat(p.SteamID);
            return HookResult.Continue;
        });
    }

    private void GirisAc(CCSPlayerController p)
    {
        var sid = p.SteamID;
        if (sid == 0 || _oturum.ContainsKey(sid) || !_bekleyen.Add(sid)) return;
        var isim = p.PlayerName; var port = _port;
        Arka("giriş kaydı", async () =>
        {
            var id = await _db.GirisAc(port, sid, isim);
            Server.NextFrame(() =>
            {
                _bekleyen.Remove(sid);
                // Oyuncu kayıt yazılırken çıktıysa satır hemen kapatılır
                if (Utilities.GetPlayers().Any(x => x.IsValid && x.SteamID == sid)) _oturum[sid] = id;
                else Arka("çıkış kaydı", () => _db.GirisKapat(id));
            });
        });
    }

    private void GirisKapat(ulong sid)
    {
        if (!_oturum.Remove(sid, out var id)) return;
        Arka("çıkış kaydı", () => _db.GirisKapat(id));
    }
}

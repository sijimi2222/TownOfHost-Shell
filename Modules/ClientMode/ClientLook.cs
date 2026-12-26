namespace TownOfHost.Modules;

/// <summary>クライアントモードで各自の画面に出す絵の種類。通信で番号を送るので、途中に足さず最後に足す</summary>
public enum ClientArt : byte
{
    None, Star, Blood, Portal, TrapSpeed, TrapSlow, TrapNotify, Beacon, Figure, Crush, Bubble,
    Rocket, Mark, Spark, Bloom, Bomb, Tower, Light, Net, Sack, Saw, Sword, Gun, Bullet,
    Snowball, Ice, Engine, Car, Drill, Fan, Cage,
    Meteor, Quake, Sand, Lava, Hole, Tornado, Tsunami, Collapse, Charge, Beam, Slash, Web, Arrow, Launch,
    Rifle, GunMark,
}

/// <summary>絵1つ分の見た目。役はこれを決めるだけで、細かい動きは RoleVisual が各自の画面で作る</summary>
/// <param name="Size">大きさ (ワールドの長さ)。何の長さかは絵ごとに RoleVisual を参照</param>
/// <param name="Angle">向き (度、右が 0)</param>
/// <param name="Color">0xRRGGBB。Player() で作るとプレイヤーの色</param>
/// <param name="Number">残り秒数など。使わない時は 0</param>
/// <param name="Follow">この人に付いて動く (位置は、その人から見たずれ)。255 なら付いていかない</param>
public readonly record struct ClientLook(ClientArt Art, float Size = 1f, float Angle = 0f, uint Color = 0xffffff,
    int Number = 0, bool Flag = false, byte Follow = ClientLook.Nobody)
{
    public const byte Nobody = byte.MaxValue;
    private const uint PlayerMark = 0x01000000;

    public static uint Player(int colorId) => PlayerMark | (uint)(colorId & 0xff);
    /// <summary>プレイヤーの色ならその番号、違えば -1</summary>
    public int PlayerColor => (Color & PlayerMark) != 0 ? (int)(Color & 0xff) : -1;

    /// <summary>会議の間は隠すだけで、終わったらまた出す絵か</summary>
    public bool Lasts => Art is ClientArt.Portal or ClientArt.TrapSpeed or ClientArt.TrapSlow or ClientArt.TrapNotify
        or ClientArt.Beacon or ClientArt.Crush or ClientArt.Cage or ClientArt.Web;

    /// <summary>"#rrggbb" を色にする</summary>
    public static uint Hex(string color) => System.Convert.ToUInt32(color.TrimStart('#'), 16) & 0xffffff;
}

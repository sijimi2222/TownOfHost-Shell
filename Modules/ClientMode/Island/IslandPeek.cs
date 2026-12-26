using UnityEngine;

namespace TownOfHost.Modules.Island;

// のぞき穴。地下をもう1つのカメラで写し、穴の中に出す。近くにいる時だけ、1秒に10回ほど写すので軽い。
internal static class IslandPeek
{
    private const float SeeDistance = 7f, Interval = 0.1f;
    private const float HalfWidth = 1.35f, HalfHeight = 0.82f; // 穴の大きさ
    private const float ViewHeight = 2f;                         // 地下で写す高さの半分

    private static Camera camera;
    private static RenderTexture picture;
    private static readonly GameObject[] holes = new GameObject[2];
    private static float next;

    internal static void Reset()
    {
        if (picture != null) { picture.Release(); Object.Destroy(picture); }
        picture = null; camera = null; next = 0f;
        holes[0] = holes[1] = null;
    }

    internal static void Build(Transform parent, Material source)
    {
        if (source == null || Camera.main == null) return;
        picture = new RenderTexture(330, 200, 16);
        var obj = new GameObject("PeekCamera");
        obj.transform.SetParent(parent, false);
        camera = obj.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = ViewHeight;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 60f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.cullingMask = Camera.main.cullingMask & ~(1 << LayerMask.NameToLayer("UI"));
        camera.targetTexture = picture;
        camera.enabled = false; // 必要な時だけ、自分で写す

        var material = new Material(source) { mainTexture = picture };
        IslandStage.Keep(material);
        var mesh = Oval(28);
        IslandStage.Keep(mesh);
        for (int i = 0; i < holes.Length; i++)
        {
            var hole = new GameObject("Peek") { layer = LayerMask.NameToLayer("Ship") };
            hole.transform.SetParent(parent, false);
            Vector2 at = i == 0 ? IslandMap.PeekLake : IslandMap.PeekMine;
            hole.transform.position = new Vector3(at.x, at.y, 4.9f);
            hole.AddComponent<MeshFilter>().sharedMesh = mesh;
            hole.AddComponent<MeshRenderer>().sharedMaterial = material;
            hole.SetActive(false);
            holes[i] = hole;
        }
    }

    private static Mesh Oval(int sides)
    {
        var points = new Vector3[sides + 1];
        var uv = new Vector2[sides + 1];
        var colors = new Color[sides + 1];
        var triangles = new int[sides * 3];
        uv[0] = new Vector2(0.5f, 0.5f);
        colors[0] = Color.white;
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.PI * 2f / sides, x = Mathf.Cos(angle), y = Mathf.Sin(angle);
            points[i + 1] = new Vector3(x * HalfWidth, y * HalfHeight, 0f);
            uv[i + 1] = new Vector2(0.5f + x * 0.5f, 0.5f + y * 0.5f);
            colors[i + 1] = new Color(0.35f, 0.35f, 0.4f); // ふちは暗く
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = (i + 1) % sides + 1;
            triangles[i * 3 + 2] = i + 1;
        }
        return new Mesh { vertices = points, uv = uv, colors = colors, triangles = triangles };
    }

    internal static void Tick(PlayerControl player, float deltaTime)
    {
        if (camera == null || picture == null) return;
        Vector2 at = player.GetTruePosition();
        int near = -1;
        if (!IslandMap.IsUnder(at) && MeetingHud.Instance == null)
            near = Vector2.Distance(at, IslandMap.PeekLake) < SeeDistance ? 0 : Vector2.Distance(at, IslandMap.PeekMine) < SeeDistance ? 1 : -1;
        for (int i = 0; i < holes.Length; i++)
            if (holes[i] != null && holes[i].activeSelf != (i == near)) holes[i].SetActive(i == near);
        next -= deltaTime;
        if (near < 0 || next > 0f) return;
        next = Interval;
        Vector2 look = near == 0 ? IslandMap.SeeLake : IslandMap.SeeMine;
        camera.transform.position = new Vector3(look.x, look.y, -20f);
        camera.Render();
    }
}

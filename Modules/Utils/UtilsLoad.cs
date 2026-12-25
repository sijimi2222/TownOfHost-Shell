using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace TownOfHost
{
    #region Sprite
    public static class UtilsSprite
    {
        // ===== 軽量化: スプライトキャッシュ =====
        // 設定メニュー(役職タブ・オプション項目)はタブ/役職の数だけ同じ画像
        // (ラベル背景・タブアイコン等)を繰り返し LoadSprite していたため、
        // 設定を開くたびに埋め込みリソースの読み込み+デコード+Texture2D生成が
        // 何百回も走り、これがホスト側の重さの一因になっていた。
        // 同じ(path, pixelsPerUnit, border)の組み合わせは一度読み込んだSpriteを使い回す。
        private static readonly Dictionary<(string path, float ppu, Vector4 border), Sprite> _spriteCache = new();
        private static readonly Dictionary<string, Texture2D> _textureCache = new();
        private static string[] _allEmbeddedImagePaths;
        // DLL に無いと分かった画像。役職ごとの画像は無い物が多く、毎回リソースを探し直していた
        private static readonly HashSet<string> _missingPaths = new();

        /// <param name="border">
        /// 9-slice(Sliced描画)用の境界(left, bottom, right, top)。
        /// SpriteRendererがSliced/Tiledモードで使われる画像を差し替える場合は、
        /// 元Spriteのborderを渡すことで、伸縮時の見た目崩れを防げる。
        /// 通常のSimple描画の画像では省略してよい(既定はVector4.zero)。
        /// </param>
        public static Sprite LoadSprite(string path, float pixelsPerUnit = 1f, Vector4 border = default)
        {
            var key = (path, pixelsPerUnit, border);
            if (_spriteCache.TryGetValue(key, out var cachedSprite) && cachedSprite != null)
                return cachedSprite;

            // 四角のまま使う (FullRect) ので、画素を読み返すための控えは持たない。画像のメモリが半分になる
            var texture = GetOrLoadTexture(path, keepReadable: false);
            if (texture == null) return null;

            Sprite sprite = null;
            try
            {
                sprite = Sprite.Create(texture, new(0, 0, texture.width, texture.height), new(0.5f, 0.5f), pixelsPerUnit, 0, SpriteMeshType.FullRect, border);
                _spriteCache[key] = sprite;
            }
            catch
            {
                Logger.Error($"\"{path}\"のSprite生成に失敗しました。", "LoadSprite");
            }
            return sprite;
        }

        /// <summary>
        /// 画像の「読み込み+デコード」だけを行いTexture2Dキャッシュに載せる。
        /// 既にキャッシュ済みならそれを返すだけで、余計な処理は走らない。
        /// </summary>
        /// <param name="keepReadable">画素を読み返せる控えをメモリに残すか (絵の形に沿って切り抜く Sprite を作る時に要る)</param>
        public static Texture2D GetOrLoadTexture(string path, bool keepReadable = true)
        {
            if (path == null || _missingPaths.Contains(path)) return null;
            if (_textureCache.TryGetValue(path, out var cached) && cached != null)
                return cached;

            Texture2D texture = null;
            try
            {
                var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(path);
                if (stream == null) { _missingPaths.Add(path); return null; }
                texture = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                using MemoryStream ms = new();
                stream.CopyTo(ms);
                ImageConversion.LoadImage(texture, ms.ToArray(), !keepReadable);
                _textureCache[path] = texture;
            }
            catch
            {
                Logger.Error($"\"{path}\"の読み込みに失敗しました。", "LoadSprite");
            }
            return texture;
        }

        /// <summary>
        /// Modに埋め込まれている画像リソースのパス一覧 (拡張子 .png) をキャッシュして返す。
        /// ロード画面での事前読み込みの進捗計算(何枚中何枚読み終えたか)に使う。
        /// </summary>
        public static string[] GetAllEmbeddedImagePaths()
        {
            return _allEmbeddedImagePaths ??= Assembly.GetExecutingAssembly()
                .GetManifestResourceNames()
                .Where(name => name.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase))
                .OrderBy(name => name, System.StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>すでにTexture2Dキャッシュに載っている埋め込み画像の枚数。</summary>
        public static int PreloadedTextureCount => _textureCache.Count;
    }
    #endregion
}

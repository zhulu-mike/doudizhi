using UnityEditor;
using UnityEngine;

namespace Doudizhu.Editor
{
    /// <summary>
    /// 牌面图片导入设置：保证 Resources/Cards 下的 PNG 以 Sprite、无压缩、无 mipmap 导入。
    /// </summary>
    public sealed class CardArtImporter : AssetPostprocessor
    {
        private const string CardFolder = "/Resources/Cards/";

        private void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            if (path.IndexOf(CardFolder, System.StringComparison.OrdinalIgnoreCase) < 0) return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 512;
        }
    }
}

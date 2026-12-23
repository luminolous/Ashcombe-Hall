using UnityEditor;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Ending illustrations (<c>_Project/Resources/Endings/*.png</c>) are UI pictures: clamped, high quality
    /// compression, up to 2048 px, trilinear mipmaps (the gallery shows them small; without mips they alias).
    /// Applies to any picture dropped or replaced there.
    /// </summary>
    public class EndingArtImporter : AssetPostprocessor
    {
        const string k_Folder = "Assets/_Project/Resources/Endings/";

        public override uint GetVersion() => 2;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(k_Folder)) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = true;
            importer.filterMode = UnityEngine.FilterMode.Trilinear;
            importer.streamingMipmaps = false;
            importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            importer.sRGBTexture = true;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}

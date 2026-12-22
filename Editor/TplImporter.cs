using System;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    // Only local source assets are read; no textures are bundled with the package.
    [ScriptedImporter(1, "tpl")]
    public sealed class TplImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            try
            {
                var images = TplReader.Read(BinaryData.Load(ctx.assetPath), warning => ctx.LogImportWarning(warning));
                string name = Path.GetFileNameWithoutExtension(ctx.assetPath);
                for (int i = 0; i < images.Length; i++)
                {
                    var source = images[i];
                    var texture = new Texture2D(source.Width, source.Height, TextureFormat.RGBA32, true)
                        { name = images.Length == 1 ? name : name + "_" + i };
                    texture.SetPixelData(source.Pixels, 0);
                    texture.Apply(true, false);
                    ctx.AddObjectToAsset("texture_" + i, texture);
                    if (i == 0) ctx.SetMainObject(texture);
                }
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
            {
                ctx.LogImportError("TPL — " + ex.Message);
            }
        }
    }
}

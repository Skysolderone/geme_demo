using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace Siege.Godot;

/// <summary>
/// 像素 3D / HD-2D 最近邻纹理缓存：从 <c>res://art/pixel3d/&lt;name&gt;.png</c> 直接读取图像并在内存中生成 <see cref="ImageTexture"/>，
/// 由着色器配合 <c>filter_nearest</c> 保持 100% 锐利像素边缘。
/// </summary>
public static class PixelTextures
{
    private static readonly Dictionary<string, Texture2D?> Cache = new(StringComparer.Ordinal);

    /// <summary>按纹理名（不含扩展名）获取 <see cref="ImageTexture"/>；缺失时返回 <c>null</c> 并仅告警一次。</summary>
    public static Texture2D? Get(string name)
    {
        if (Cache.TryGetValue(name, out Texture2D? cached))
        {
            return cached;
        }

        string resPath = $"res://art/pixel3d/{name}.png";
        Texture2D? loaded = ResourceLoader.Exists(resPath) ? ResourceLoader.Load<Texture2D>(resPath) : null;
        if (loaded is null)
        {
            string filePath = ProjectSettings.GlobalizePath(resPath);
            if (!File.Exists(filePath))
            {
                GD.PushWarning($"[pixel3d] 找不到像素纹理 {filePath}");
                Cache[name] = null;
                return null;
            }

            var image = new Image();
            Error err = image.Load(filePath);
            if (err != Error.Ok)
            {
                GD.PushWarning($"[pixel3d] 加载像素纹理失败 {filePath}：{err}");
                Cache[name] = null;
                return null;
            }

            loaded = ImageTexture.CreateFromImage(image);
        }

        Cache[name] = loaded;
        return loaded;
    }
}

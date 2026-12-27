using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Quark.Asset;

namespace Quark
{
    /// <summary>
    ///  清单的读写与校验；
    /// <para>清单就是 v1 的 QuarkManifest（ 为其超集），因此 v1 的 loader 可以直接消费  产物。</para>
    /// </summary>
    public static class QuarkManifestIO
    {
        static readonly UTF8Encoding utf8NoBom = new UTF8Encoding(false);

        /// <summary>
        /// 序列化清单；
        /// </summary>
        /// <param name="manifest">清单</param>
        /// <param name="aesKey">AES 密钥，为空则输出明文</param>
        /// <returns>清单文本（可能为 Base64 密文）</returns>
        public static string Serialize(QuarkManifest manifest, string aesKey)
        {
            if (manifest == null)
                return string.Empty;
            var json = QuarkUtility.ToJson(manifest);
            return EncryptManifestJson(json, aesKey);
        }

        static string EncryptManifestJson(string json, string aesKey)
        {
            if (string.IsNullOrEmpty(aesKey))
                return json;
            var keyBytes = QuarkUtility.GenerateBytesAESKey(aesKey);
            if (keyBytes.Length == 0)
                return json;
            return QuarkUtility.AESEncryptStringToString(json, keyBytes);
        }

        /// <summary>
        /// 一次序列化同时返回清单内容与明文哈希；构建/安装清单时避免重复 JSON 序列化。
        /// </summary>
        /// <param name="manifest">清单</param>
        /// <param name="aesKey">AES 密钥，为空则输出明文</param>
        /// <param name="hash">清单明文的 MD5（十六进制小写）</param>
        /// <returns>清单文本（可能为 Base64 密文）</returns>
        public static string SerializeWithHash(QuarkManifest manifest, string aesKey, out string hash)
        {
            hash = string.Empty;
            if (manifest == null)
                return string.Empty;
            var json = QuarkUtility.ToJson(manifest);
            hash = QuarkUtility.ComputeMD5(json);
            return EncryptManifestJson(json, aesKey);
        }

        /// <summary>
        /// 反序列化清单；
        /// 失败时返回 false 并给出错误信息（避免 v1 那种“吞异常返回 null”的歧义）。
        /// </summary>
        /// <param name="content">清单文本</param>
        /// <param name="aesKey">AES 密钥</param>
        /// <param name="manifest">解析结果</param>
        /// <param name="error">错误信息</param>
        /// <returns>是否成功</returns>
        public static bool TryParse(string content, string aesKey, out QuarkManifest manifest, out string error)
        {
            manifest = null;
            error = string.Empty;
            if (string.IsNullOrEmpty(content))
            {
                error = "清单内容为空";
                return false;
            }
            var plain = content;
            if (!string.IsNullOrEmpty(aesKey))
            {
                try
                {
                    var keyBytes = QuarkUtility.GenerateBytesAESKey(aesKey);
                    if (keyBytes.Length > 0)
                        plain = QuarkUtility.AESDecryptStringToString(content, keyBytes);
                }
                catch (Exception e)
                {
                    error = "清单解密失败：" + e.Message;
                    return false;
                }
            }
            try
            {
                manifest = QuarkUtility.ToObject<QuarkManifest>(plain);
            }
            catch (Exception e)
            {
                error = "清单反序列化失败：" + e.Message;
                return false;
            }
            if (manifest == null)
            {
                error = "清单反序列化结果为空";
                return false;
            }
            if (manifest.BundleInfoDict == null)
                manifest.BundleInfoDict = new Dictionary<string, QuarkBundleAsset>();
            return true;
        }

        /// <summary>
        /// 计算清单明文的 MD5（十六进制小写）
        /// </summary>
        /// <param name="manifest">清单</param>
        public static string ComputeManifestHash(QuarkManifest manifest)
        {
            if (manifest == null)
                return string.Empty;
            return QuarkUtility.ComputeMD5(QuarkUtility.ToJson(manifest));
        }

        /// <summary>
        /// 计算文本的 MD5
        /// </summary>
        /// <param name="content">文本内容</param>
        public static string ComputeTextHash(string content)
        {
            return QuarkUtility.ComputeMD5(content ?? string.Empty);
        }

        /// <summary>
        /// 读取本地清单及其哈希；
        /// 文件不存在时返回 false，且不视为错误。
        /// </summary>
        /// <param name="settings">更新配置</param>
        /// <param name="manifest">本地清单</param>
        /// <param name="hash">本地清单哈希（取自 .hash 文件；文件缺失时回退为 BuildHash）</param>
        /// <param name="error">错误信息</param>
        /// <returns>是否存在可用的本地清单</returns>
        public static bool TryLoadLocal(QuarkUpdateSettings settings, out QuarkManifest manifest, out string hash, out string error)
        {
            manifest = null;
            hash = string.Empty;
            error = string.Empty;
            if (settings == null)
            {
                error = "settings 为空";
                return false;
            }
            var catalogPath = settings.GetCatalogPath();
            if (!File.Exists(catalogPath))
                return false;
            string content;
            try
            {
                content = File.ReadAllText(catalogPath, utf8NoBom);
            }
            catch (Exception e)
            {
                error = "读取本地清单失败：" + e.Message;
                return false;
            }
            if (!TryParse(content, settings.AesKey, out manifest, out error))
                return false;
            var hashPath = settings.GetCatalogHashPath();
            if (File.Exists(hashPath))
            {
                try
                {
                    hash = File.ReadAllText(hashPath, utf8NoBom).Trim();
                }
                catch
                {
                    hash = string.Empty;
                }
            }
            if (string.IsNullOrEmpty(hash))
                hash = manifest.BuildHash;
            return true;
        }

        /// <summary>
        /// 保存清单到本地；
        /// 使用“临时文件 + 原子替换”，避免写入中断留下半个清单。
        /// </summary>
        /// <param name="settings">更新配置</param>
        /// <param name="manifest">清单</param>
        /// <param name="error">错误信息</param>
        /// <returns>是否成功</returns>
        public static bool SaveLocal(QuarkUpdateSettings settings, QuarkManifest manifest, out string error)
        {
            error = string.Empty;
            if (settings == null || manifest == null)
            {
                error = "参数为空";
                return false;
            }
            try
            {
                QuarkUtility.CreateFolder(settings.PersistentRoot);
                string hash;
                var content = SerializeWithHash(manifest, settings.AesKey, out hash);
                WriteAtomic(settings.GetCatalogPath(), content);
                WriteAtomic(settings.GetCatalogHashPath(), hash);
                return true;
            }
            catch (Exception e)
            {
                error = "保存本地清单失败：" + e.Message;
                return false;
            }
        }

        /// <summary>
        /// 原子写入文本文件
        /// </summary>
        /// <param name="path">目标路径</param>
        /// <param name="content">文本内容</param>
        public static void WriteAtomic(string path, string content)
        {
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
                Directory.CreateDirectory(folder);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, content ?? string.Empty, utf8NoBom);
            if (File.Exists(path))
                File.Delete(path);
            File.Move(tmp, path);
        }

        /// <summary>
        /// 安全读取文本
        /// </summary>
        /// <param name="path">路径</param>
        /// <param name="content">内容</param>
        /// <returns>是否成功</returns>
        public static bool TryReadText(string path, out string content)
        {
            content = string.Empty;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return false;
            try
            {
                content = File.ReadAllText(path, utf8NoBom);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 校验清单条目是否完整（键名/哈希/大小）；
        /// 用于构建后自检与发布前检查。
        /// </summary>
        /// <param name="manifest">清单</param>
        /// <param name="errors">错误列表</param>
        /// <returns>是否通过</returns>
        public static bool ValidateManifest(QuarkManifest manifest, List<string> errors)
        {
            if (errors == null)
                errors = new List<string>();
            if (manifest == null)
            {
                errors.Add("清单为空");
                return false;
            }
            if (manifest.BundleInfoDict == null || manifest.BundleInfoDict.Count == 0)
                errors.Add("清单中没有任何包体");
            if (manifest.BundleInfoDict != null)
            {
                foreach (var pair in manifest.BundleInfoDict)
                {
                    var bundle = pair.Value;
                    if (bundle == null)
                    {
                        errors.Add("包体信息为空：" + pair.Key);
                        continue;
                    }
                    if (string.IsNullOrEmpty(pair.Key))
                        errors.Add("包体键名为空");
                    if (string.IsNullOrEmpty(bundle.Hash))
                        errors.Add("包体缺少哈希：" + pair.Key);
                    if (bundle.BundleSize <= 0)
                        errors.Add("包体大小非法：" + pair.Key);
                    if (bundle.QuarkAssetBundle == null)
                        errors.Add("包体缺少 AB 描述：" + pair.Key);
                }
            }
            return errors.Count == 0;
        }
    }
}

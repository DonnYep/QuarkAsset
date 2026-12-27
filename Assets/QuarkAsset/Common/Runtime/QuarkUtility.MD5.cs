using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Security.Cryptography;

namespace Quark
{
    public partial class QuarkUtility
    {
        #region MD5
        const int FileHashBufferSize = 64 * 1024;
        const string HexChars = "0123456789abcdef";
        [ThreadStatic] static byte[] fileHashBuffer;

        static byte[] GetFileHashBuffer()
        {
            if (fileHashBuffer == null)
                fileHashBuffer = new byte[FileHashBufferSize];
            return fileHashBuffer;
        }

        static string HashBytesToHex(byte[] hashBytes)
        {
            if (hashBytes == null || hashBytes.Length == 0)
                return string.Empty;
            var chars = new char[hashBytes.Length * 2];
            for (int i = 0; i < hashBytes.Length; i++)
            {
                var value = hashBytes[i];
                chars[i * 2] = HexChars[value >> 4];
                chars[i * 2 + 1] = HexChars[value & 15];
            }
            return new string(chars);
        }

        /// <summary>
        /// 计算字符串的MD5哈希值
        /// </summary>
        /// <param name="input">输入字符串</param>
        /// <returns>MD5哈希字符串</returns>
        public static string ComputeMD5(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;
                
            using (MD5 md5 = MD5.Create())
            {
                byte[] inputBytes = Encoding.UTF8.GetBytes(input);
                byte[] hashBytes = md5.ComputeHash(inputBytes);
                return HashBytesToHex(hashBytes);
            }
        }
        
        /// <summary>
        /// 计算文件的MD5哈希值
        /// </summary>
        /// <param name="filePath">文件路径</param>
        /// <returns>MD5哈希字符串</returns>
        public static string ComputeFileMD5(string filePath)
        {
            if (!File.Exists(filePath))
                return string.Empty;

            using (FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, FileHashBufferSize, FileOptions.SequentialScan))
            {
                return ComputeStreamMD5(stream);
            }
        }
        
        /// <summary>
        /// 计算字节数组的MD5哈希值
        /// </summary>
        /// <param name="bytes">字节数组</param>
        /// <returns>MD5哈希字符串</returns>
        public static string ComputeBytesMD5(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                return string.Empty;
                
            using (MD5 md5 = MD5.Create())
            {
                byte[] hashBytes = md5.ComputeHash(bytes);
                return HashBytesToHex(hashBytes);
            }
        }
        
        /// <summary>
        /// 计算流的MD5哈希值
        /// </summary>
        /// <param name="stream">输入流</param>
        /// <returns>MD5哈希字符串</returns>
        public static string ComputeStreamMD5(Stream stream)
        {
            if (stream == null || !stream.CanRead)
                return string.Empty;

            var canSeek = stream.CanSeek;
            var position = canSeek ? stream.Position : 0L;
            if (canSeek)
                stream.Position = 0;
            try
            {
                using (MD5 md5 = MD5.Create())
                {
                    var buffer = GetFileHashBuffer();
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        md5.TransformBlock(buffer, 0, read, null, 0);
                    md5.TransformFinalBlock(buffer, 0, 0);
                    return HashBytesToHex(md5.Hash);
                }
            }
            finally
            {
                if (canSeek)
                    stream.Position = position;
            }
        }

        /// <summary>
        /// 按顺序把多个文件的内容流式喂给同一个 MD5，不把文件读入内存。
        /// </summary>
        /// <param name="filePaths">文件路径集合，按枚举顺序拼接内容</param>
        /// <returns>拼接内容的 MD5（十六进制小写）</returns>
        public static string ComputeFilesMD5(IEnumerable<string> filePaths)
        {
            if (filePaths == null)
                return string.Empty;
            using (MD5 md5 = MD5.Create())
            {
                var buffer = GetFileHashBuffer();
                foreach (var filePath in filePaths)
                {
                    if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                        continue;
                    using (FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, FileHashBufferSize, FileOptions.SequentialScan))
                    {
                        int read;
                        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                            md5.TransformBlock(buffer, 0, read, null, 0);
                    }
                }
                md5.TransformFinalBlock(buffer, 0, 0);
                return HashBytesToHex(md5.Hash);
            }
        }

        /// <summary>
        /// 一边复制文件一边计算 MD5，复制与哈希共用一次顺序读取；
        /// 用于构建产物发布，避免“先 File.Copy 再读目标文件”的双重 IO。
        /// </summary>
        /// <param name="sourceFilePath">源文件</param>
        /// <param name="destinationFilePath">目标文件</param>
        /// <param name="copiedBytes">实际复制的字节数</param>
        /// <returns>复制内容的 MD5（十六进制小写）</returns>
        public static string CopyFileAndComputeMD5(string sourceFilePath, string destinationFilePath, out long copiedBytes)
        {
            copiedBytes = 0;
            using (var input = new FileStream(sourceFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, FileHashBufferSize, FileOptions.SequentialScan))
            using (var output = new FileStream(destinationFilePath, FileMode.Create, FileAccess.Write, FileShare.None, FileHashBufferSize, FileOptions.SequentialScan))
            using (MD5 md5 = MD5.Create())
            {
                var buffer = GetFileHashBuffer();
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    md5.TransformBlock(buffer, 0, read, null, 0);
                    copiedBytes += read;
                }
                md5.TransformFinalBlock(buffer, 0, 0);
                return HashBytesToHex(md5.Hash);
            }
        }
        #endregion
    }
}

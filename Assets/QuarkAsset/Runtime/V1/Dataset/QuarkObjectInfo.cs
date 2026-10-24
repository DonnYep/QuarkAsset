using System;
using UnityEngine;

namespace Quark.Asset
{
    /// <summary>
    /// Editor模式下在dataset中显示信息使用的数据结构
    /// </summary>
    [Serializable]
    public class QuarkObjectInfo : IEquatable<QuarkObjectInfo>
    {
        [SerializeField]
        string objectName;
        [SerializeField]
        string objectExtension;
        [SerializeField]
        string objectPath;
        [SerializeField]
        string objectType;
        [SerializeField]
        string bundleName;
        [SerializeField]
        long objectSize;
        [SerializeField]
        string objectFormatBytes;
        [SerializeField]
        bool objectValid;
        /// <summary>
        ///  资源的名称；
        /// </summary>
        public string ObjectName
        {
            get { return objectName; }
            set { objectName = value; }
        }
        /// <summary>
        /// 资源的后缀名；
        /// </summary>
        public string ObjectExtension
        {
            get { return objectExtension; }
            set { objectExtension = value; }
        }
        /// <summary>
        /// 资源在Assets目录下的相对路径；
        /// </summary>
        public string ObjectPath
        {
            get { return objectPath; }
            set { objectPath = value; }
        }
        /// <summary>
        /// 资源在unity中的类型；
        /// </summary>
        public string ObjectType
        {
            get { return objectType; }
            set { objectType = value; }
        }
        /// <summary>
        /// 资源所在的AB包的名称；
        /// </summary>
        public string BundleName
        {
            get { return bundleName; }
            set { bundleName = value; }
        }
        public long ObjectSize
        {
            get { return objectSize; }
            set { objectSize = value; }
        }
        public string ObjectFormatBytes
        {
            get { return objectFormatBytes; }
            set { objectFormatBytes = value; }
        }
        public bool ObjectValid
        {
            get { return objectValid; }
            set { objectValid = value; }
        }
        [SerializeField]
        string address;
        /// <summary>
        /// v2 的寻址键；为空表示只能按资源名/路径寻址
        /// </summary>
        public string Address
        {
            get { return address; }
            set { address = value; }
        }

        public bool Equals(QuarkObjectInfo other)
        {
            return other.ObjectName == this.ObjectName &&
                other.ObjectPath == this.ObjectPath &&
                other.BundleName == this.BundleName &&
                other.ObjectExtension == this.ObjectExtension;
        }
    }
}

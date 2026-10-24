using System;
using UnityEngine;
namespace Quark.Asset
{
    /// <summary>
    /// Assetbundle 模式下，manifest中包含的资源寻址对象；
    /// </summary>
    [Serializable]
    public class QuarkObject : IEquatable<QuarkObject>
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
        /// <summary>
        /// 资源寻址 address；
        /// v2 新增字段，与 ObjectPath 解耦；v1 读取时忽略。
        /// </summary>
        [SerializeField]
        string address;
        /// <summary>
        /// 资源寻址 address（v2 主键）；
        /// <para>v1 的加载接口使用 ObjectName/ObjectPath，v2 使用 address。</para>
        /// </summary>
        public string Address
        {
            get { return address; }
            set { address = value; }
        }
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
        public bool Equals(QuarkObject other)
        {
            return other.ObjectName == this.ObjectName &&
                other.ObjectPath == this.ObjectPath &&
                other.BundleName == this.BundleName &&
                other.ObjectExtension == this.ObjectExtension;
        }
    }
}
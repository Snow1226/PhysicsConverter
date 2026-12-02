using System;

namespace Neigerium.PhysicsConverter.Editor
{
    [Serializable]
    public class PackageVersion
    {
        public string name;
        public string displayName;
        public string version;

        public Version Version
        {
            get
            {
                var ver = version.Split('.');
                return new Version(int.Parse(ver[0]), int.Parse(ver[1]), int.Parse(ver[2]));
            }
        }
    }
}

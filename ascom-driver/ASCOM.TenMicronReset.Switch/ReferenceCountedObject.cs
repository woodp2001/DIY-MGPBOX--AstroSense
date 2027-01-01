using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ASCOM.TenMicronReset
{
    /// <summary>
    /// Base class for COM-exposed ASCOM driver objects hosted inside the Local Server.
    /// Tracks active client object instances so the server process exits cleanly
    /// once all ASCOM clients dispose or release their references.
    /// </summary>
    [ComVisible(false)]
    public class ReferenceCountedObject
    {
        private int _released;

        public ReferenceCountedObject()
        {
            LocalServer.CountObject();
        }

        protected void ReleaseObject()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                LocalServer.UncountObject();
                LocalServer.ExitIf();
            }
        }

        ~ReferenceCountedObject()
        {
            ReleaseObject();
        }
    }
}

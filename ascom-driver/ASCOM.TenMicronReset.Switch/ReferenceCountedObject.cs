using System;
using System.Runtime.InteropServices;

namespace ASCOM.TenMicronReset
{
    /// <summary>
    /// Base class for COM-exposed ASCOM driver objects hosted inside the Local Server.
    /// Tracks active client object instances so the server process exits cleanly
    /// once all ASCOM clients release their references.
    /// </summary>
    [ComVisible(false)]
    public class ReferenceCountedObject
    {
        public ReferenceCountedObject()
        {
            LocalServer.CountObject();
        }

        ~ReferenceCountedObject()
        {
            LocalServer.UncountObject();
            LocalServer.ExitIf();
        }
    }
}

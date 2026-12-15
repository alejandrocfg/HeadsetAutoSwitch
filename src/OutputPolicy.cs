using System;
using System.Collections.Generic;

namespace HeadsetAutoSwitch
{
    internal sealed class OutputChoice
    {
        public string Key;
        public string EndpointId;
    }

    internal static class OutputPolicy
    {
        // The configured USB charging output takes priority while Windows reports it active.
        // Unknown power with no charging output yields null: silence is never treated as off.
        public static OutputChoice Choose(PowerState state, AppSettings settings, ICollection<string> activeEndpointIds)
        {
            if (!String.IsNullOrEmpty(settings.ChargingEndpointId) && activeEndpointIds != null &&
                activeEndpointIds.Contains(settings.ChargingEndpointId))
                return new OutputChoice { Key = "charging", EndpointId = settings.ChargingEndpointId };
            if (state == PowerState.On) return new OutputChoice { Key = "on", EndpointId = settings.OnEndpointId };
            if (state == PowerState.Off) return new OutputChoice { Key = "off", EndpointId = settings.OffEndpointId };
            return null;
        }
    }
}

using ClassLibrary2;
using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CapitalizeFiestLetter
{
    public class CapitalizeFiestLetter : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)
                serviceProvider.GetService(typeof(IPluginExecutionContext));

            var trace = (ITracingService)
                serviceProvider.GetService(typeof(ITracingService));

            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity))
            {
                return;
            }

            var target = (Entity)context.InputParameters["Target"];
            trace.Trace("Target entity: {0}", target.LogicalName);

            if (!target.Contains("cr638_request"))
            {
                trace.Trace("cr638_request not found");
                return;
            }

            var value = target.GetAttributeValue<string>("cr638_request");

            if (!string.IsNullOrWhiteSpace(value))
            {
                var newVal = char.ToUpper(value[0]) + value.Substring(1);
                target["cr638_request"] = newVal;
                trace.Trace("Value updated successfully");
            }
        }
    }
}

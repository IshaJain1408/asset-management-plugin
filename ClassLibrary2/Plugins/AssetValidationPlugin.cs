using ClassLibrary2.Helpers;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace ClassLibrary2.Plugins
{
    public class AssetValidationPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);
            var tracer = (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            if (!(context.InputParameters.Contains("Target") &&
                  context.InputParameters["Target"] is Entity target &&
                  target.LogicalName == "cr638_assetrequests"))
            {
                return;
            }

            tracer.Trace("AssetValidationPlugin started. Message={0}", context.MessageName);

            Entity entity = target;

            if (context.MessageName == "Update" &&
                context.PreEntityImages != null &&
                context.PreEntityImages.Contains("PreImage"))
            {
                var pre = context.PreEntityImages["PreImage"];

                foreach (var attr in pre.Attributes)
                {
                    if (!entity.Contains(attr.Key))
                        entity[attr.Key] = attr.Value;
                }
            }
            Entity preImage = null;

            if (context.PreEntityImages != null &&
                context.PreEntityImages.Contains("PreImage"))
            {
                preImage = context.PreEntityImages["PreImage"];
            }

            if (context.MessageName == "Update")
            {
                ClassLibrary2.Helpers.AssetServices.TrackAssetHistory(
                    target,
                    preImage,
                    service,
                    context,
                    tracer
                );
            }

            try
            {
                tracer.Trace("Running CopyAssetData");
                ClassLibrary2.Helpers.AssetServices.CopyAssetData(entity, service, tracer);

                tracer.Trace("Running ValidateAssetQuantity");
                ClassLibrary2.Helpers.AssetServices.ValidateAssetQuantity(entity, service, tracer);

                tracer.Trace("Running PreventDuplicateRequest");
                ClassLibrary2.Helpers.AssetServices.PreventDuplicateRequest(entity, service, tracer);

                tracer.Trace("Running ValidateDates");
                ClassLibrary2.Helpers.AssetServices.ValidateDates(entity,tracer);


                if (context.MessageName == "Create")
                {
                    ClassLibrary2.Helpers.AssetServices.UpdateAssetCount(entity, service, tracer, true);
                }

                if (context.MessageName == "Delete")
                {
                    var targetRef = (EntityReference)context.InputParameters["Target"];

                    var record = service.Retrieve(
                        targetRef.LogicalName,
                        targetRef.Id,
                        new ColumnSet("cr638_asset", "cam_requestquantity")
                    );

                    ClassLibrary2.Helpers.AssetServices.UpdateAssetCount(record, service, tracer, false);
                }

                tracer.Trace("Running PreventOverlappingBooking");
                ClassLibrary2.Helpers.AssetServices.PreventOverlappingBooking(entity, service);
            }
            catch (Exception ex)
            {
                tracer.Trace("Validation Error: {0}", ex.ToString());
                throw;
            }
            tracer.Trace("AssetValidationPlugin completed.");
        }
    }
}
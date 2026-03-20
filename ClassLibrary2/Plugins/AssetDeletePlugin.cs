using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace ClassLibrary2.Plugins
{
    public class AssetDeletePlugin : IPlugin
    {
        private const string StatusField = "cr638_status";
        private const int APPROVED_STATUS_VALUE = 488030003;

        private const string AssetLookup = "cr638_asset";
        private const string QuantityField = "cam_requestquantity";
        private const string AssetTable = "cr638_assets";
        private const string AvailableCountField = "cr638_availablecount";

        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)
                serviceProvider.GetService(typeof(IPluginExecutionContext));

            var serviceFactory = (IOrganizationServiceFactory)
                serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service = serviceFactory.CreateOrganizationService(context.UserId);

            if (context.MessageName != "Delete")
                return;

            if (!context.InputParameters.Contains("Target"))
                return;

            var targetRef = (EntityReference)context.InputParameters["Target"];

            var request = service.Retrieve(
                targetRef.LogicalName,
                targetRef.Id,
                new ColumnSet(StatusField, AssetLookup, QuantityField)
            );

            var status = request.GetAttributeValue<OptionSetValue>(StatusField)?.Value;

            if (status != APPROVED_STATUS_VALUE)
            {
                throw new InvalidPluginExecutionException(
                    "Only Approved records can be deleted."
                );
            }

            var assetRef = request.GetAttributeValue<EntityReference>(AssetLookup);
            int quantity = request.GetAttributeValue<int>(QuantityField);

            if (assetRef == null)
                return;

            var asset = service.Retrieve(
                AssetTable,
                assetRef.Id,
                new ColumnSet(AvailableCountField)
            );

            int available = asset.GetAttributeValue<int?>(AvailableCountField) ?? 0;

            available += quantity;

            Entity updateAsset = new Entity(AssetTable, assetRef.Id);
            updateAsset[AvailableCountField] = available;

            service.Update(updateAsset);
        }
    }
}
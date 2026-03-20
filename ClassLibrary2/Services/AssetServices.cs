using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace ClassLibrary2.Helpers
{
    public static class AssetServices
    {
        private const string RequestAssetLookupAttr = "cr638_asset";
        private const string AssetTableLogicalName = "cr638_assets";
        private const int AVAILABLE_OPTION_VALUE = 764790001;

        public static void ValidateAssetQuantity(Entity target, IOrganizationService service, ITracingService tracer = null)
        {
            tracer?.Trace("ValidateAssetQuantity: started.");

            if (!target.Contains("cam_requestquantity"))
                throw new InvalidPluginExecutionException("Requested Quantity (cam_requestquantity) is required.");

            var assetRef = target.GetAttributeValue<EntityReference>(RequestAssetLookupAttr);
            if (assetRef == null)
                throw new InvalidPluginExecutionException("Asset (cr638_asset) is required.");

            int requestedQty = target.GetAttributeValue<int>("cam_requestquantity");
            tracer?.Trace("requestedQty={0}, assetRef={1}:{2}", requestedQty, assetRef.LogicalName, assetRef.Id);

            Entity asset;
            try
            {
                tracer?.Trace("Retrieving asset {0}:{1}", AssetTableLogicalName, assetRef.Id);
                asset = service.Retrieve(
                    AssetTableLogicalName,
                    assetRef.Id,
                    new ColumnSet("cr638_availablecount", "cr638_availability")
                );
            }
            catch (Exception ex)
            {
                tracer?.Trace("Retrieve failed: {0}", ex);
                throw;
            }

            if (asset == null)
                throw new InvalidPluginExecutionException("Selected asset was not found.");

            int availableCount = asset.GetAttributeValue<int?>("cr638_availablecount") ?? 0;
            tracer?.Trace("cr638_availablecount={0}", availableCount);

            var availabilityOsv = asset.GetAttributeValue<OptionSetValue>("cr638_availability");
            int? availabilityValue = availabilityOsv?.Value;

            tracer?.Trace("cr638_availability OptionSetValue={0}",
                availabilityValue.HasValue ? availabilityValue.Value.ToString() : "(null)");

            bool isAvailable = availabilityValue.HasValue && availabilityValue.Value == AVAILABLE_OPTION_VALUE;

            if (!isAvailable)
                throw new InvalidPluginExecutionException("Asset is not available.");

            if (requestedQty > availableCount)
            {
                throw new InvalidPluginExecutionException(
                    $"Requested quantity ({requestedQty}) exceeds available assets ({availableCount}).");
            }

            tracer?.Trace("ValidateAssetQuantity: completed OK.");
        }

        public static void PreventDuplicateRequest(Entity target, IOrganizationService service, ITracingService tracer)
        {
            tracer.Trace("PreventDuplicateRequest started");

            var assetRef = target.GetAttributeValue<EntityReference>("cr638_asset");
            var name = target.GetAttributeValue<string>("cr638_request");

            tracer.Trace("AssetRef: {0}", assetRef == null ? "NULL" : assetRef.Id.ToString());
            tracer.Trace("Name: {0}", name ?? "NULL");

            if (assetRef == null || string.IsNullOrEmpty(name))
            {
                tracer.Trace("Required attributes missing");
                return;
            }

            QueryExpression query = new QueryExpression("cr638_assetrequests");
            query.ColumnSet = new ColumnSet(false);

            query.Criteria.AddCondition("cr638_asset", ConditionOperator.Equal, assetRef.Id);
            query.Criteria.AddCondition("cr638_request", ConditionOperator.Equal, name);

            if (target.Id != Guid.Empty)
                query.Criteria.AddCondition("cr638_assetrequestsid", ConditionOperator.NotEqual, target.Id);

            var result = service.RetrieveMultiple(query);

            tracer.Trace("Duplicate Count: {0}", result.Entities.Count);

            if (result.Entities.Count > 0)
                throw new InvalidPluginExecutionException("Duplicate request exists with same Name and Asset.");
        }

        public static void ValidateDates(Entity target, ITracingService tracer)
        {
            tracer.Trace("ValidateDates started");

            if (!target.Contains("cam_assigneddate") || !target.Contains("cr638_returndate"))
            {
                tracer.Trace("Dates not found in entity");
                return;
            }

            DateTime start = target.GetAttributeValue<DateTime>("cam_assigneddate");
            DateTime end = target.GetAttributeValue<DateTime>("cr638_returndate");

            tracer.Trace("Start Date: {0}", start);
            tracer.Trace("End Date: {0}", end);

            if (end < start)
                throw new InvalidPluginExecutionException("Return Date cannot be before Assigned Date.");
        }

        public static void UpdateAssetCount(Entity target, IOrganizationService service, ITracingService tracer, bool isCreate)
        {
            tracer.Trace("UpdateAssetCount started");

            var assetRef = target.GetAttributeValue<EntityReference>("cr638_asset");
            int qty = target.GetAttributeValue<int>("cam_requestquantity");

            if (assetRef == null)
                return;

            var asset = service.Retrieve(
                "cr638_assets",
                assetRef.Id,
                new ColumnSet("cr638_availablecount")
            );

            int available = asset.GetAttributeValue<int?>("cr638_availablecount") ?? 0;

            tracer.Trace("Current Available Count: {0}", available);

            if (isCreate)
                available -= qty;
            else
                available += qty;

            Entity updateAsset = new Entity("cr638_assets", assetRef.Id);
            updateAsset["cr638_availablecount"] = available;

            service.Update(updateAsset);

            tracer.Trace("Updated Available Count: {0}", available);
        }

        public static void CopyAssetData(Entity target, IOrganizationService service, ITracingService tracer)
        {
            tracer.Trace("CopyAssetData started");

            var assetRef = target.GetAttributeValue<EntityReference>("cr638_asset");

            if (assetRef == null)
            {
                tracer.Trace("Asset lookup missing");
                return;
            }

            var asset = service.Retrieve(
                "cr638_assets",
                assetRef.Id,
                new ColumnSet("cam_category", "cr638_availablecount")
            );

            if (!target.Contains("cam_assettype") || target["cam_assettype"] == null)
            {
                var categoryRef = asset.GetAttributeValue<EntityReference>("cam_category");

                if (categoryRef != null)
                {
                    target["cam_assettype"] = new EntityReference(
                        categoryRef.LogicalName,
                        categoryRef.Id
                    );

                    tracer.Trace("Category copied from Asset");
                }
            }

            if (!target.Contains("cam_requestquantity"))
            {
                int available = asset.GetAttributeValue<int?>("cr638_availablecount") ?? 0;

                target["cam_requestquantity"] = available;

                tracer.Trace("Request Quantity copied from Asset Available Count");
            }

            tracer.Trace("CopyAssetData completed");
        }


        public static void TrackAssetHistory(
    Entity target,
    Entity preImage,
    IOrganizationService service,
    IPluginExecutionContext context,
    ITracingService tracer)
        {
            tracer.Trace("TrackAssetHistory started");

            if (!target.Contains("cr638_asset"))
            {
                tracer.Trace("Asset not changed");
                return;
            }

            var newAsset = target.GetAttributeValue<EntityReference>("cr638_asset");
            var oldAsset = preImage?.GetAttributeValue<EntityReference>("cr638_asset");

            if (oldAsset != null && newAsset != null && oldAsset.Id == newAsset.Id)
            {
                tracer.Trace("Asset is same, no history needed");
                return;
            }

            Entity history = new Entity("cam_assethistory");

            history["cam_name"] = "Asset Change - " + DateTime.UtcNow.ToString("yyyyMMddHHmmss");

            history["cam_assetrequest"] =
                new EntityReference(context.PrimaryEntityName, context.PrimaryEntityId);

            if (oldAsset != null)
                history["cam_oldasset"] = oldAsset;

            if (newAsset != null)
                history["cam_newasset"] = newAsset;

            history["cam_changeddate"] = DateTime.UtcNow;

            history["cam_changedby"] =
                new EntityReference("systemuser", context.UserId);

            service.Create(history);

            tracer.Trace("TrackAssetHistory completed");
        }
        public static void PreventOverlappingBooking(Entity target, IOrganizationService service)
        {
            if (!target.Contains("cr638_asset") ||
                !target.Contains("cam_assigneddate") ||
                !target.Contains("cr638_returndate"))
                return;

            var assetRef = target.GetAttributeValue<EntityReference>("cr638_asset");

            DateTime start = target.GetAttributeValue<DateTime>("cam_assigneddate");
            DateTime end = target.GetAttributeValue<DateTime>("cr638_returndate");

            QueryExpression query = new QueryExpression("cr638_assetrequests");
            query.ColumnSet = new ColumnSet(false);

            query.Criteria.AddCondition("cr638_asset", ConditionOperator.Equal, assetRef.Id);
            query.Criteria.AddCondition("cam_assigneddate", ConditionOperator.LessThan, end);
            query.Criteria.AddCondition("cr638_returndate", ConditionOperator.GreaterThan, start);

            var result = service.RetrieveMultiple(query);

            if (result.Entities.Count > 0)
                throw new InvalidPluginExecutionException("Asset is already booked during this time.");
        }
    }
}
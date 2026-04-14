using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DgBaseService.DgGenericResponse;
using DgIntegration.DgDMS;
using DgSubmission.DgHistorySubmissionService;
using Terrasoft.Common;
using Terrasoft.Core;
using Terrasoft.Core.DB;
using Terrasoft.Core.Entities;
using LookupConst = DgMasterData.DgLookupConst;

namespace DgIntegration.DgERP
{
    public class CancelOrderService
    {
        private UserConnection UserConnection;
        private Guid SubmissionId;
        private ERPService erpService;
        private DMSService dmsService;
        private List<CancelOrderGroup> cancelList;
        private List<Dictionary<string, string>> lineDetailList;
        public CancelOrderService(UserConnection userConnection, Guid SubmissionId)
        {
            this.UserConnection = userConnection;
            this.SubmissionId = SubmissionId;
            this.erpService = new ERPService(userConnection);
            this.dmsService = new DMSService(userConnection);
        }

        public async Task<GeneralResponse> Process()
        {
            var response = new GeneralResponse();
            try
            {
                var lineDetails = GetCancelItem();
                if (lineDetails.Count == 0) {
                    throw new Exception("No data can be processed to Cancel Order");
                }

                this.lineDetailList = lineDetails;

                var cancelOrderGrouping = lineDetails
                    .GroupBy(item => item["SalesOrderId"])
                    .Select(item => new CancelOrderGroup {
                        SalesOrderId = item.Key,
                        CancelOrderList = item.Select(order => new Dictionary<string, string> {
                            {"id", order["SalesOrderLineId"]},
                            {"cancellationReason", order["CancelReason"]},
                        }).ToList()
                    })
                    .ToList();

                await CancelOrderProcess(cancelOrderGrouping);

                //Remove all the related erp order info 
                new Delete(UserConnection)
                    .From("DgERPOrderInfo")
                    .Where("DgLineDetailId").In(Column.Parameters(lineDetails.Select(item => item["Id"]).ToList()))
                    .Execute();

                var lineCancel = this.lineDetailList
                    .Where(item => string.IsNullOrEmpty(item["Message"]))
                    .ToList();
                
                var unreserveGroup = lineCancel
                    .Where(item => !string.IsNullOrEmpty(item["ReservationId"]))
                    .GroupBy(item => new {ReservationId = item["ReservationId"], DeliveryStatus = item["DeliveryStatus"]})
                    .Select(item => (item.Key.ReservationId, item.Key.DeliveryStatus))
                    .ToList();

                if (unreserveGroup.Count > 0) {
                    await UnreserveStockProcess(unreserveGroup);
                }

                new Update(UserConnection, "DgLineDetail")
                    .Set("DgReservationID", Column.Parameter(string.Empty))
                    .Set("DgIsCommon", Column.Parameter(false))
                    .Set("DgIsUERP", Column.Parameter(false))
                    .Set("DgIsMMAG", Column.Parameter(false))
                    .Set("DgReleasedToIPL", Column.Parameter(false))
                    .Set("DgSalesOrderId", Column.Parameter(string.Empty))
                    .Set("DgSalesOrderLineId", Column.Parameter(string.Empty))
                    .Set("DgDMSOrderID", Column.Parameter(string.Empty))
                    .Set("DgDateTimeReleased", Column.Parameter(null, "DateTime"))
                    .Set("DgPreDeliveryDate", Column.Parameter(null, "DateTime"))
                    .Set("DgDeviceIMEI", Column.Parameter(string.Empty))
                    .Where("Id").In(Column.Parameters(lineCancel.Select(item => Guid.Parse(item["Id"])).ToList()))
                    .Execute();

                response.Success = true;
                response.Message = $"Success Cancelling Order";
            }
            catch (System.Exception e)
            {
                response.Success = false;
                response.Message = e.Message;
            }

            return response;
        }

        private async Task CancelOrderProcess(List<CancelOrderGroup> cancelOrderGroup)
        {
            var cancel = new CancelOrder(UserConnection);
            for (int i = 0; i < cancelOrderGroup.Count; i++) {
                var orderItem = cancelOrderGroup[i];
                var param = cancel.GetParam(orderItem.SalesOrderId);

                try
                {
                    var result = await erpService.CancelOrder(param, orderItem.SalesOrderId);

                    using (var dbExecutor = UserConnection.EnsureDBConnection()) {
                        try
                        {
                            dbExecutor.StartTransaction();

                            new Delete(UserConnection)
                                .From("DgERPOrderInfo")
                                .Where("DgSOID").IsEqual(Column.Parameter(orderItem.SalesOrderId))
                            .Execute();

                            new Update(UserConnection, "DgLineDetail")
                                .Set("DgSalesOrderId", Column.Parameter(string.Empty))
                                .Set("DgSalesOrderLineId", Column.Parameter(string.Empty))
                                .Set("DgSOID", Column.Parameter(string.Empty))
                                .Set("DgPreDeliveryDate", Column.Parameter(string.Empty))
                                .Set("DgDeliveryStatusId", Column.Parameter(null, "Guid"))
                                .Set("DgOFSDoNo", Column.Parameter(string.Empty))
                                .Where("DgSalesOrderId").IsEqual(Column.Parameter(orderItem.SalesOrderId))
                            .Execute();

                            dbExecutor.CommitTransaction();
                        }
                        catch (System.Exception e)
                        {
                            dbExecutor.RollbackTransaction();
                            throw new Exception(e.Message);
                        }
                    }

                    
                }
                catch (System.Exception e)
                {
                    var index = this.lineDetailList.FindIndex(item => {
                        var soItemList = param.salesOrderItem.Select(so => so.id).ToList();
                        return soItemList.Contains(item["SalesOrderLineId"]);
                    });
                    if (index != -1 && this.lineDetailList[index] != null) {
                        this.lineDetailList[index]["Message"] = e.Message;
                    }
                    throw new Exception(e.Message); 
                }
            }
        }

        private async Task UnreserveStockProcess(List<(string ReservationId, string DeliveryStatus)> reserveGroup)
        {
            var unreserve = new UnreserveStock(UserConnection);

            for (int i = 0; i < reserveGroup.Count; i++) {
                try
                {
                    var param = new ReserveStockRequest();
                    if (!string.IsNullOrEmpty(reserveGroup[i].DeliveryStatus) && reserveGroup[i].DeliveryStatus == "In Transit")
                    {
                        param = unreserve.GetParamWithIMEI(reserveGroup[i].ReservationId);
                    } else
                    {
                        param = unreserve.GetParam(reserveGroup[i].ReservationId);
                    }
                    await dmsService.UnreserveStock(unreserve.GetParam(param));

                    HistorySubmissionService.InsertHistory(
                        UserConnection: UserConnection,
                        SubmissionId: SubmissionId,
                        CreatedById: UserConnection.CurrentUser.ContactId,
                        OpsId: LookupConst.Ops.ADD,
                        SectionId: LookupConst.Section.RELEASED_TO_MESAD,
                        Remark: $"[Unreserve] ReservationID: {reserveGroup[i].ReservationId} Store ID: {param.place.id}"
                    );
                }
                catch (System.Exception e)
                {
                    throw new Exception(e.Message);
                }
            }
        }

        private List<Dictionary<string, string>> GetCancelItem()
        {
            var result = new List<Dictionary<string, string>>();
            var esq = new EntitySchemaQuery(UserConnection.EntitySchemaManager, "DgERPOrderInfo");
            var columns = new Dictionary<string, EntitySchemaQueryColumn>();

            columns.Add("LineDetailId", esq.AddColumn("DgLineDetail.Id"));
            columns.Add("SAPSOID", esq.AddColumn("DgLineDetail.DgSalesOrderId"));
            columns.Add("ERPLineID", esq.AddColumn("DgERPLineID"));
            columns.Add("CancelReason", esq.AddColumn("DgLineDetail.DgOrderCancelReason.DgCode"));
            columns.Add("ReservationId", esq.AddColumn("DgLineDetail.DgReservationID"));
            columns.Add("DeliveryStatus", esq.AddColumn("DgLineDetail.DgDeliveryStatus.Name"));

            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgLineDetail.DgSubmission.Id", SubmissionId));
            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgLineDetail.DgCancelOrder", true));

            var filterCancelOrder = new EntitySchemaQueryFilterCollection(esq, LogicalOperationStrict.And);
            filterCancelOrder.Add(esq.CreateFilterWithParameters(FilterComparisonType.NotEqual, "DgLineDetail.DgSalesOrderId", string.Empty));
            filterCancelOrder.Add(esq.CreateFilterWithParameters(FilterComparisonType.IsNotNull, "DgLineDetail.DgSalesOrderId"));
            esq.Filters.Add(filterCancelOrder);

            // esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.IsNull, "DgLineDetail.DgPreDeliveryDate"));
            // esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.IsNull, "DgLineDetail.DgDeliveryStatus"));

            var entities = esq.GetEntityCollection(UserConnection);
            foreach (var entity in entities) {
                result.Add(new Dictionary<string, string> {
                    {"Id", entity.GetTypedColumnValue<Guid>(columns["LineDetailId"].Name).ToString()},
                    {"SalesOrderId", entity.GetTypedColumnValue<string>(columns["SAPSOID"].Name)},
                    {"SalesOrderLineId", entity.GetTypedColumnValue<string>(columns["ERPLineID"].Name)},
                    {"CancelReason", entity.GetTypedColumnValue<string>(columns["CancelReason"].Name)},
                    {"ReservationId", entity.GetTypedColumnValue<string>(columns["ReservationId"].Name)},
                    {"DeliveryStatus", entity.GetTypedColumnValue<string>(columns["DeliveryStatus"].Name)},
                    {"Message", string.Empty}
                });
            }

            return result;
        }
    }

    public class CancelOrderGroup
    {
        public string SalesOrderId { get; set; }
        public List<Dictionary<string, string>> CancelOrderList { get; set; }
        public string Message { get; set; }
    }
} 
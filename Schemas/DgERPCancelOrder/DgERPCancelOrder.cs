using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.ServiceModel.Web;
using System.ServiceModel.Activation;
using System.Threading.Tasks;
using Terrasoft.Configuration;
using Terrasoft.Core;
using Terrasoft.Core.DB;
using Terrasoft.Core.Entities;
using Terrasoft.Common;
using Terrasoft.Web.Common;
using Terrasoft.Web.Http.Abstractions;
using Newtonsoft.Json;

namespace DgIntegration.DgERP
{
    public class CancelOrder
    {
        protected UserConnection UserConnection;
        public string SalesOrderId = string.Empty;

        public CancelOrder(UserConnection UserConnection)
        {
            this.UserConnection = UserConnection;
        }

        public virtual ERPCancelOrderRequest GetParam(ERPCancelOrderRequest Param)
        {
            if (Param.salesOrderItem == null || (Param.salesOrderItem != null && Param.salesOrderItem.Count == 0)) {
                throw new Exception("sales order item cannot be null or empty");
            }

            foreach (var order in Param.salesOrderItem) {
                if (order.cancellationReason == null || string.IsNullOrEmpty(order.cancellationReason)) {
                    throw new Exception("Cancellation reason is empty. Cancellation reason cannot be empty. Please choose the cancellation reason");
                }
            }

            return Param;
        }

        public virtual ERPCancelOrderRequest GetParam(string SalesOrderId)
        {
            this.SalesOrderId = SalesOrderId;
            var param = BuildRequest(SalesOrderId);
            return GetParam(param);
        }

        public virtual ERPCancelOrderRequest BuildRequest(string SalesOrderId)
        {
            var esq = new EntitySchemaQuery(UserConnection.EntitySchemaManager, "DgERPOrderInfo");
            var columns = new Dictionary<string, EntitySchemaQueryColumn>();

            columns.Add("SalesOrderID", esq.AddColumn("DgLineDetail.DgSalesOrderId"));
            columns.Add("No", esq.AddColumn("DgLineDetail.DgNo"));
            columns.Add("CancelCode", esq.AddColumn("DgLineDetail.DgOrderCancelReason.DgCode"));
            columns.Add("SalesOrderLineID", esq.AddColumn("DgERPLineID"));
            
            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgLineDetail.DgSalesOrderId", SalesOrderId));

            var entities = esq.GetEntityCollection(UserConnection);
            if (entities.Count == 0) {
                throw new Exception("No line detail can be processed");
            }

            var request = new ERPCancelOrderRequest();
            var listItem = new List<CancelOrderItem>();

            foreach (var entity in entities) {
                var cancellationReason = entity.GetTypedColumnValue<string>(columns["CancelCode"].Name);
                listItem.Add(new CancelOrderItem {
                    id = entity.GetTypedColumnValue<string>(columns["SalesOrderLineID"].Name),
                    cancellationReason = string.IsNullOrEmpty(cancellationReason) ? "00" : cancellationReason
                });
            }
            
            request.salesOrderItem = listItem;
            return GetParam(request);
        }
    }
}
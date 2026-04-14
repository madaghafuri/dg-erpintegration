using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DgBaseService.DgGenericResponse;
using DgBaseService.DgHelpers;
using DgIntegration.DgCalculateTaxFeeService;
using DgIntegration.DgERP;
using DgSubmission.DgHistorySubmissionService;
using DgSubmission.DgLineDetail;
using Newtonsoft.Json;
using Terrasoft.Common;
using Terrasoft.Core;
using Terrasoft.Core.DB;
using Terrasoft.Core.Entities;

namespace DgIntegration.DgSendToERP
{
    public class SendToERP
    {
        private Guid SubmissionId;
        private UserConnection UserConnection;
        private CalculateTaxFeeService CalculateTaxFeeService;
		private ERPService ERPService;
		private List<LineDetailERP> LineDetailList;
        public SendToERP(UserConnection userConnection, Guid SubmissionId)
        {
            this.SubmissionId = SubmissionId;
            this.UserConnection = userConnection;
            CalculateTaxFeeService = new CalculateTaxFeeService(userConnection);
			this.ERPService = new ERPService(userConnection);
        }

        public virtual async Task<GeneralResponse> Process()
        {
            var result = new GeneralResponse();
			var soNumber = string.Empty;

            try
			{
				this.LineDetailList = GetLineDetails();
				if (LineDetailList.Count == 0) {
					throw new Exception("No line detail can be processed to ERP");
				}
				var lineIds = LineDetailList.Select(item => item.Id).ToList();

				await CalculateTaxFee(lineIds);

                var brn = GetCustomerBRN(SubmissionId);

				var customerExist = CheckCustomerExists(brn);
				if (customerExist != null && customerExist.Count == 0) {
					await CreateCustomerProcess(lineIds);
				}

				soNumber = await CreateSalesOrderProcess(lineIds);

				var lineSuccess = this.LineDetailList
					.Where(item => !string.IsNullOrEmpty(item.SONumber) && !string.IsNullOrEmpty(item.SOLineId))
					.ToList();
				var lineFail = this.LineDetailList.Except(lineSuccess).ToList();

				UpdateSONumber(lineSuccess, lineFail, soNumber);

				result.Success = true;
				result.Message = $"Success creating order with SO {soNumber}";
			}
			catch (System.Exception e)
			{
				result.Success = false;
				result.Message = e.Message;
			}

            return result;
        }

		protected virtual async Task<string> CreateSalesOrderProcess(List<Guid> LineIds)
        {
            var salesOrderId = string.Empty;
            var salesOrder = new SalesOrder(UserConnection);
            var param = salesOrder.GetParam(LineIds);
            var log = new CustomLog(UserConnection, string.Empty);
            log.AddMessage($"JSON Request: {Environment.NewLine}{JsonConvert.SerializeObject(param)}", true);

            try
            {
                var result = await ERPService.SalesOrder(param);
                log.Name = $"Create_Sales_Order_{result.id}";
                log.AddMessage($"JSON Response: {Environment.NewLine}{JsonConvert.SerializeObject(param)}", true);
                string nccfSONumber = param.partyCharacteristic.Find(item => item.name == "PurchaseOrderByCustomer")?.value ?? string.Empty;

                foreach (var order in result.salesOrderItem) {
                    var index = this.LineDetailList.FindIndex(item => item.LineId == int.Parse(order.orderLineItemNumber));
                    if (index != -1 && this.LineDetailList[index] != null) {
                        this.LineDetailList[index].SONumber = nccfSONumber;
                        this.LineDetailList[index].ERPSONumber = result.id;
                        this.LineDetailList[index].SOLineId = order.id;
                    }

                    if (this.LineDetailList[index].SOItemList == null)
                    {
                        this.LineDetailList[index].SOItemList = new List<SalesOrderItemResponse>();
                    }
                    this.LineDetailList[index].SOItemList.Add(order);
                }
                salesOrderId = result.id; 
            }
            catch (Exception e)
            {
                log.AddMessage($"Create Sales Order is Failed: {Environment.NewLine}{e.Message}{Environment.NewLine}{e.ToString()}", true);
                SendErrorEmail(salesOrderId, string.Empty, "Create Sales Order", log, e.Message);

                throw new Exception(e.Message);
            } finally {
                log.SaveToFile();
            }

            return salesOrderId;
        }
        protected virtual string GetCustomerBRN(Guid SubmissionId)
        {
            string brn = string.Empty;
            var query = new Select(UserConnection)
                .Column("crm", "DgBRN").As("BRN")
                .From("DgCRMGroup").As("crm")
                .InnerJoin("DgSubmission").As("s").On("s", "DgCRMGroupId").IsEqual("crm", "Id")
                .Where("s", "Id").IsEqual(Column.Parameter(SubmissionId)) as Select;

            using (var dbExecutor = UserConnection.EnsureDBConnection())
            {
                using (var dataReader = query.ExecuteReader(dbExecutor))
                {
                    while (dataReader.Read())
                    {
                        brn = dataReader.GetColumnValue<string>("BRN");
                    }
                }
            }

            return brn;
        }

		protected virtual async Task CreateCustomerProcess(List<Guid> LineIds)
        {
            var log = new CustomLog(UserConnection, string.Empty);
            try
            {
                var createCustomer = new NewCustomer(UserConnection);
                var param = createCustomer.GetParam(LineIds);

                log.AddMessage($"JSON Request: {Environment.NewLine}{JsonConvert.SerializeObject(param)}", true);
                
                var result = await ERPService.CreateCustomer(param);               
                log.AddMessage($"JSON Request: {Environment.NewLine}{JsonConvert.SerializeObject(result)}", true);

                foreach (var id in LineIds) {
                    var index = this.LineDetailList.FindIndex(item => item.Id == id);
                    this.LineDetailList[index].SOCustomerId = result.id;
                }

                var crmGroupSelect = new Select(UserConnection)
                    .Column("crmGroup", "DgBRN")
                    .Column("crmGroup", "DgName")
                    .Column(Column.Const(result.id))
                    .From("DgCRMGroup").As("crmGroup")
                    .InnerJoin("DgSubmission").As("submission").On("submission", "DgCRMGroupId").IsEqual("crmGroup", "Id")
                    .Where("submission", "Id").In(Column.Parameter(this.SubmissionId));

                new InsertSelect(UserConnection)
                    .Into("DgERPCustomerInfo")
                    .Set("DgIdNumber", "DgCustomerName", "DgERPCustomerCode")
                    .FromSelect(crmGroupSelect)
                    .Execute();

                new Update(UserConnection, "DgLineDetail")
                    .Set("DgSalesOrderCustomerId", Column.Parameter(result.id))
                    .Where("Id").In(Column.Parameters(LineIds))
                    .Execute();

                new UpdateSelect(UserConnection, "DgCRMGroup", "crmGroup")
                    .Set("DgSOCustomerId", Column.Parameter(result.id))
                    .From("DgCRMGroup", "crmGroup")
                    .InnerJoin("DgSubmission").As("submission").On("submission", "DgCRMGroupId").IsEqual("crmGroup", "Id")
                    .Where("submission", "Id").IsEqual(Column.Parameter(SubmissionId))
                    .Execute();
            }
            catch (Exception e)
            {
                log.AddMessage($"Create Customer is Failed: {Environment.NewLine}{e.Message}{Environment.NewLine}{e.ToString()}", true);
                throw new Exception(e.Message);                
            }
        }

		protected virtual List<string> CheckCustomerExists(string BRN)
        {
            if (BRN == string.Empty)
            {
                throw new Exception("BRN is empty. Fill in the BRN");
            }
            var esq = new EntitySchemaQuery(UserConnection.EntitySchemaManager, "DgERPCustomerInfo");
            var columns = new Dictionary<string, EntitySchemaQueryColumn>();

            columns.Add("ERPCustomerCode", esq.AddColumn("DgERPCustomerCode"));
            
            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgIdNumber", BRN));

            var entities = esq.GetEntityCollection(UserConnection);
            if (entities.Count == 0) {
                return new List<string>();
            }

            var result = new List<string>();
            foreach (var entity in entities) {
                result.Add(entity.GetTypedColumnValue<string>(columns["ERPCustomerCode"].Name));
            }

            return result;
        }

		protected void SendErrorEmail(string SOId, string ReservationId, string Case, CustomLog log, string ErrorMessage)
        {
            try {
                string email = Terrasoft.Core.Configuration.SysSettings.GetValue<string>(UserConnection, "DgEmailNotification_CreateSalesOrderFailed", string.Empty);
                string message = $"Dear User,"
                    + $"<br><br>{Case} for {SOId} has been Failed, "
                    + $"due to the following Exception: <strong>{ErrorMessage}</strong>. <br><br>"
                    + $"The stock for this <strong>{SOId}</strong> has been cancelled. Please find the cancellation IDs below: <br>"
                    + $"ReservationID: {ReservationId ?? string.Empty}"
                    + $"<br><br>This message is auto-generated by NCCF.";

                var param = new MailParam() {
                    Subject = $"NCCF {Case} Failed from SAP",
                    Message = message,
                    To = email,
                    DefaultFooterMessage = true
                };

                log.AddMessage($"Send email to {email} for error notification", true);
                Mail.Send(UserConnection, "nccf2-uerp-socreation@celcomdigi.com", param);
            } catch (Exception e) {
                log.AddMessage($"Send email error: {e.ToString()}", true);
            }
        }

        protected virtual List<LineDetailERP> GetLineDetails()
		{
			var result = new List<LineDetailERP>();
			
			var esq = new EntitySchemaQuery(UserConnection.EntitySchemaManager, "DgLineDetail");
            var columns = new Dictionary<string, EntitySchemaQueryColumn>();

            columns.Add("Id", esq.AddColumn("Id"));
			columns.Add("No", esq.AddColumn("DgNo"));
			columns.Add("LineId", esq.AddColumn("DgLineId"));
			
			columns["No"].OrderByAsc(0);
			columns["LineId"].OrderByAsc(1);

            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgIsUERP", false));
            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgReleasedToUERP", true));
			esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgSubmission.Id", this.SubmissionId));
			
			var entities = esq.GetEntityCollection(UserConnection);
			foreach(var entity in entities) {
				var data = new LineDetailERP();
				data.Id = entity.GetTypedColumnValue<Guid>(columns["Id"].Name);
				data.LineId = entity.GetTypedColumnValue<int>(columns["LineId"].Name);
				
				result.Add(data);
			}
			
			return result;
		}

        protected virtual async Task CalculateTaxFee(List<Guid> LineDetails)
        {
			try {
				await CalculateTaxFeeService
					.SetParam(LineDetails)
					.Request();
					
				var errorReq = CalculateTaxFeeService.GetBatchError();
				if(errorReq.Count > 0) {
					throw new Exception(string.Join("\n", errorReq));
				}
				
				var response = CalculateTaxFeeService.GetBatchResponse();
				for (int i = 0; i < CalculateTaxFeeService.LineDetailList.Count; i++) {
					try {
						var resItem = response[0];
						var result = resItem?.Body?.calculateTaxFeeResponse?.ResultOfOperationReply;
						var success = result?.resultMessage == "success" ? true : false;
						if(!success) {
							throw new Exception(result?.resultMessage);
						}

						var reply = resItem?.Body?.calculateTaxFeeResponse?.CalculateTaxFeeReply;
						var feeAmountCalculated = reply?.feeAmtCalculated;
						var feeItemCode = reply?.feeItemCode;

						new Update(UserConnection, "DgFeeDetail")
							.Set("DgFeeAmount", Column.Parameter(Convert.ToDecimal(feeAmountCalculated)))
							.Where("DgLineDetailId").IsEqual(Column.Parameter(CalculateTaxFeeService.LineDetailList[i]))
							.And("DgFeeItemCode").IsEqual(Column.Parameter(feeItemCode))
						.Execute();
					} catch(Exception) {
						continue;
					}
				}
			} catch(Exception) {}
        }

        protected virtual void UpdateSONumber(List<LineDetailERP> LineIdsSuccess, List<LineDetailERP> LineIdsFail, string SONumber)
        {
            DateTime now = DateTime.UtcNow;

            using (var dbExecutor = UserConnection.EnsureDBConnection())
            {
                try
                {
                    dbExecutor.StartTransaction();
                    foreach(var line in LineIdsSuccess) {
                        new Update(UserConnection, "DgLineDetail")
                            .Set("DgSOID", Column.Parameter(line.SONumber))
                            .Set("DgDateTimeReleased", Column.Parameter(now))
                            .Set("Dg3PLReleasedById", Column.Parameter(UserConnection.CurrentUser.ContactId))
                            .Set("DgIsUERP", Column.Parameter(true))
                            .Set("DgCancelItemIMS", Column.Parameter(false))
                            .Set("DgSalesOrderId", Column.Parameter(line.ERPSONumber))
                            .Set("DgOFSDoNo", Column.Parameter(line.ERPSONumber))
                            .Where("Id").IsEqual(Column.Parameter(line.Id))
                        .Execute();

                        foreach (var item in line.SOItemList) {
                            new Insert(UserConnection)
                                .Into("DgERPOrderInfo")
                                .Set("DgLineDetailId", Column.Parameter(line.Id))
                                .Set("DgERPLineID", Column.Parameter(item.id))
                                .Set("DgSOID", Column.Parameter(line.ERPSONumber))
                                .Set("DgLineItemNumber", Column.Parameter(int.Parse(item.orderLineItemNumber)))
                                .Set("DgMaterialCode", Column.Parameter(item.product.productSpecification.id))
                            .Execute();
                        }
                    }
                    dbExecutor.CommitTransaction();
                }
                catch (System.Exception e)
                {
                    dbExecutor.RollbackTransaction();
                    throw new Exception(e.Message);
                }
            }
			
			
			foreach(var line in LineIdsFail) {
				new Update(UserConnection, "DgLineDetail")
					.Set("DgReleasedToUERP", Column.Parameter(false))
					.Where("Id").IsEqual(Column.Parameter(line.Id))
				.Execute();
			}
			
			HistorySubmissionService.ReleaseUERP(
				UserConnection: UserConnection,
				SubmissionId: this.SubmissionId,
				SOId: SONumber,
				CreatedById: UserConnection.CurrentUser.ContactId
			);
        }
    }

	public class LineDetailERP
	{
		public Guid Id { get; set; }
		public int No { get; set; }
		public int LineId { get; set; }
		public string SONumber { get; set; }
		public string SOCustomerId { get; set; }
		public string SOLineId { get; set; }
        public string ERPSONumber { get; set; }
        public List<SalesOrderItemResponse> SOItemList { get; set; }
	}
}
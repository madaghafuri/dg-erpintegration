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
using ISAEntityHelper.EntityHelper;
using DgCSGIntegration.DgOrderFees;
using System.Data.Common;

namespace DgIntegration.DgERP
{
    public class SalesOrder
    {
        protected UserConnection UserConnection;
        protected string SONumber = string.Empty;

        public SalesOrder(UserConnection UserConnection)
        {
            this.UserConnection = UserConnection;
        }

        public virtual ERPSalesOrderRequest GetParam(ERPSalesOrderRequest Param)
        {
            if (string.IsNullOrEmpty(Param.orderType)) {
                throw new Exception("order type cannot be null or empty");
            }

            if (Param.relatedParty == null || (Param.relatedParty != null && Param.relatedParty.Count == 0)) {
                throw new Exception("related party cannot be null or empty");
            }

            if (Param.partyCharacteristic == null || (Param.partyCharacteristic != null && Param.partyCharacteristic.Count == 0)) {
                throw new Exception("party characteristic cannot be null or empty");
            }

            if (string.IsNullOrEmpty(Param.orderDate)) {
                throw new Exception("order date cannot be null or empty");
            }

            if (Param.orderCharacteristic == null || (Param.orderCharacteristic != null && Param.orderCharacteristic.Count == 0)) {
                throw new Exception("order characteristic cannot be null or empty");
            }

            if (Param.salesOrderItem == null || (Param.salesOrderItem != null && Param.salesOrderItem.Count == 0)) {
                throw new Exception("sales order item cannot be null or empty");
            }

            return Param;
        }

        public string GetSONumber()
        {
            return SONumber;
        }

        public virtual ERPSalesOrderRequest GetParam(Guid SubmissionId)
        {
            var query = BuildRequestSubmission(SubmissionId);
            ERPSalesOrderRequest param = BuildRequest(query.entities, query.columns);

            return GetParam(param);
        }

        public virtual ERPSalesOrderRequest GetParam(List<Guid> lineDetailIds)
        {
            var query = BuildRequestLineDetail(lineDetailIds);
            ERPSalesOrderRequest param = BuildRequest(query.entities, query.columns);

            return GetParam(param);
        }

        protected virtual List<Dictionary<string, string>> GetTaxListDetail(Guid FeeDetailId) {
            var esq = new EntitySchemaQuery(UserConnection.EntitySchemaManager, "DgTaxListDetail");
            var columns = new Dictionary<string, EntitySchemaQueryColumn>();

            columns.Add("TaxListDetailId", esq.AddColumn("Id"));
            columns.Add("TaxAmount", esq.AddColumn("DgTaxAmount"));
            
            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgFeeDetail.Id", FeeDetailId));

            var entities = esq.GetEntityCollection(UserConnection);
            if (entities.Count == 0) {
                return new List<Dictionary<string, string>>();
            }

            var result = new List<Dictionary<string, string>>();

            foreach (var entity in entities) {
                result.Add(new Dictionary<string, string> {
                    {"Id", entity.GetTypedColumnValue<Guid>(columns["TaxListDetailId"].Name).ToString()},
                    {"TaxAmount", entity.GetTypedColumnValue<decimal>(columns["TaxAmount"].Name).ToString("F2")}
                });
            }
            return result;
        }

        protected virtual dynamic BuildRequestSubmission(Guid SubmissionId)
        {
            var query = BuildQueryLine();
            EntitySchemaQuery esq = query.esq;
            Dictionary<string, EntitySchemaQueryColumn> columns = query.columns;

            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgSubmission.Id", SubmissionId));
            
            var entities = esq.GetEntityCollection(UserConnection);
            return new {
                entities,
                columns
            };
        }

        protected virtual dynamic BuildRequestLineDetail(List<Guid> LineDetailIds)
        {
            var query = BuildQueryLine();
            EntitySchemaQuery esq = query.esq;
            Dictionary<string, EntitySchemaQueryColumn> columns = query.columns;

            var filterGroup = new EntitySchemaQueryFilterCollection(esq, LogicalOperationStrict.Or);
            foreach (var id in LineDetailIds) {
                filterGroup.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "Id", id));
            }
            esq.Filters.Add(filterGroup);
            
            var entities = esq.GetEntityCollection(UserConnection);
            return new {
                entities,
                columns
            };
        }

        protected virtual List<SalesOrderItem> GetSalesOrderItem(Guid LineDetailId, string SubscriberType, string IMSIType, int LineID)
        {
            var query = $@"
                SELECT 
                    fee.Id AS FeeDetailId,
                    ld.Id AS LineDetailId,
                    ld.DgLineId AS lineDetail_lineID,
                    ld.DgNo AS LineNumber,
                    fee.DgSuppOfferIndex AS SuppOfferIndex,
                    fee.DgOFSCode AS DgOFSCode,
                    fee.DgResModeID AS DgResModeID,
                    fee.DgOriginalFeeAmount AS DgOriginalFeeAmount,
                    fee.DgFeeAmount AS DgFeeAmount,
                    fee.DgWaiveAmount AS DgWaiveAmount,
                    fee.DgFeeType AS DgFeeType,
                    fee.DgFeeItemCode AS DgFeeItemCode,
                    fee.DgFeeName AS DgFeeName,
                    offer.DgOfferName as OfferName
                FROM DgFeeDetail fee
                OUTER APPLY (
                    SELECT TOP 1
                        *
                    FROM DgOffering
                    WHERE (fee.DgOfferID = DgOffering.DgOfferID
                            AND fee.DgResModeID = DgOffering.DgOracleItemCode)
                        OR (fee.DgOfferID = DgOffering.DgOfferID)
                ) offer
                INNER JOIN DgLineDetail ld ON ld.Id = fee.DgLineDetailId
                WHERE fee.DgLineDetailId = '{LineDetailId}'
                    AND fee.DgSuppOfferIndex > 0
                    AND fee.DgPaymentType != 'CHARGEACCOUNT'
                ORDER BY fee.CreatedOn ASC
            ";
            var customQuery = new CustomQuery(UserConnection, query);
            
            var result = new List<SalesOrderItem>();
            using (var dbExecutor = UserConnection.EnsureDBConnection())
            {
                using (var dataReader = customQuery.ExecuteReader(dbExecutor))
                {
                    while (dataReader.Read())
                    {
                        var resModeID = dataReader.GetColumnValue<string>("DgResModeID");
                        var ofsCode = dataReader.GetColumnValue<string>("DgOFSCode");

                        var advPaymentCode = Terrasoft.Core.Configuration.SysSettings.GetValue<string>(UserConnection, "DgADVPaymentCode", "50000036");
                        var occPromoCode = Terrasoft.Core.Configuration.SysSettings.GetValue<string>(UserConnection, "DgBizOCCCode", "50000051");
                        var mappedCode = new Dictionary<string, string>
                        {
                            {"MIS_200016529", advPaymentCode},
                            {"MIS_200016653", occPromoCode}
                        };
                        var IsUERPCode = mappedCode.ContainsKey(ofsCode);
                        var materialCode = !string.IsNullOrEmpty(resModeID) && (ofsCode != resModeID)
                            ? resModeID 
                            : IsUERPCode 
                                ? mappedCode[ofsCode]
                                : ofsCode;

                        var taxList = GetTaxListDetail(dataReader.GetColumnValue<Guid>("FeeDetailId"));
                        var tax = taxList.FirstOrDefault();
                        
                        var feeAmount = dataReader.GetColumnValue<decimal>("DgFeeAmount");
                        var originalFeeAmount = dataReader.GetColumnValue<decimal>("DgOriginalFeeAmount");
                        var priceValue = originalFeeAmount == decimal.MinValue ? feeAmount : originalFeeAmount;
                        var waiveAmount = dataReader.GetColumnValue<decimal>("DgWaiveAmount");       

                        var feeItemCode = dataReader.GetColumnValue<string>("DgFeeItemCode");
                        var feeItemCodeInt = !string.IsNullOrEmpty(feeItemCode) ? Convert.ToInt32(feeItemCode) : 0;
                        string chargeToBill = feeItemCodeInt >= 600000 && feeItemCodeInt <= 699999 ? "N" : "Y";

                        var isServiceFee = feeItemCodeInt >= 900000;

                        var promoCode = dataReader.GetColumnValue<string>("OfferName");
                        
                        var orderNoteList = new List<Note> {
                            new Note {
                                type = "LongText",
                                id = "ZEXT",
                                text = dataReader.GetColumnValue<int>("lineDetail_lineID").ToString()
                            },
                            new Note
                            {
                                type = "LongText",
                                id = "ZSUB",
                                text = SubscriberType
                            },
                            new Note
                            {
                                type = "LongText",
                                id = "ZOFF",
                                text = "PostPaid"
                            },
                            new Note
                            {
                                type = "LongText",
                                id = "ZCTB",
                                text = chargeToBill
                            }
                        };

                        if (!string.IsNullOrEmpty(promoCode))
                        {
                            orderNoteList.Add(new Note
                            {
                                type = "LongText",
                                id = "ZPRC",
                                text = promoCode
                            });
                        }

                        var itemPriceList = new List<ItemPrice>
                        {
                            new ItemPrice
                            {
                                type = "OrderPrice",
                                priceType = "ZPR0",
                                amount = new Amount
                                {
                                    value = priceValue,
                                    unit = "MYR"
                                }
                            }
                        };

                        if (waiveAmount > decimal.MinValue || waiveAmount > 0) {
                            itemPriceList.Add(new ItemPrice {
                                type = "OrderPrice",
                                priceType = "ZDIA",
                                amount = new Amount {
                                    value = waiveAmount,
                                    unit = "MYR"
                                }
                            });
                        }

                        result.Add(new SalesOrderItem {
                            id = "",
                            type = isServiceFee && priceValue == 0 ? "ZKLS" : null,
                            note = orderNoteList,
                            product = new SalesOrderProduct {
                                productSpecification = new SalesProductSpec {
                                    id = materialCode
                                }
                            },
                            quantity = new Quantity {
                                amount = 1, 
                                unit = "EA"
                            },
                            productionPlant = "CM11",
                            itemPrice = isServiceFee && priceValue == 0
                                ? new List<ItemPrice>()
                                : itemPriceList
                        });
                    }
                }
            }
            
            
            if (!string.IsNullOrEmpty(IMSIType) && IMSIType == "3in1 USIM_Half Size")
                {
                    var simPackageCode = Terrasoft.Core.Configuration.SysSettings.GetValue<string>(UserConnection, "DgSIMPackageCode", "USI_200018342");
                    var note  = new List<Note>
                    {
                        new Note {
                            type = "LongText",
                            id = "ZEXT",
                            text = LineID.ToString()
                        },
                        new Note
                        {
                            type = "LongText",
                            id = "ZSUB",
                            text = SubscriberType
                        }, 
                        new Note
                        {
                            type = "LongText",
                            id = "ZOFF",
                            text = "PostPaid"
                        },
                        new Note
                        {
                            type = "LongText",
                            id = "ZCTB",
                            text = "N"
                        }
                    };
                    result.Add(new SalesOrderItem {
                        id = "",
                        note = note,
                        product = new SalesOrderProduct {
                            productSpecification = new SalesProductSpec {
                                id = simPackageCode 
                            }
                        },
                        quantity = new Quantity {
                            amount = 1, 
                            unit = "EA"
                        },
                        productionPlant = "CM11",
                        itemPrice = new List<ItemPrice> {
                            new ItemPrice {
                                type = "OrderPrice",
                                priceType = "ZPR0",
                                amount = new Amount {
                                    value = new decimal(0.0),
                                    unit = "MYR"
                                }
                            }
                        }
                    });
                }

            return result;
        }

        protected virtual dynamic BuildQueryLine()
        {
            var esq = new EntitySchemaQuery(UserConnection.EntitySchemaManager, "DgLineDetail");
            var columns = new Dictionary<string, EntitySchemaQueryColumn>();
            
            columns.Add("LineDetailId", esq.AddColumn("Id"));
            columns.Add("SalesOrderId", esq.AddColumn("DgSalesOrderId"));
            columns.Add("SalesOrderCustomerId", esq.AddColumn("DgSubmission.DgCRMGroup.DgSOCustomerId"));
            columns.Add("DateTimeReleased", esq.AddColumn("DgDateTimeReleased"));
            columns.Add("LineNumber", esq.AddColumn("DgNo"));
            columns.Add("SalesOffice", esq.AddColumn("DgSubmission.DgRegion.DgERPCode"));
            columns.Add("NCCF_LineID", esq.AddColumn("DgLineId"));
            columns.Add("BRN", esq.AddColumn("DgSubmission.DgCRMGroup.DgBRN"));

            columns.Add("BillingAddress", esq.AddColumn("DgSubmission.DgCRMGroup.DgBillingAddress"));
            columns.Add("BillingCity", esq.AddColumn("DgSubmission.DgCRMGroup.DgCityAdmInformationBilling.Name"));
            columns.Add("BillingCountry", esq.AddColumn("DgSubmission.DgCRMGroup.DgCountryAdmInformationBilling.Name"));
            columns.Add("BillingPostCode", esq.AddColumn("DgSubmission.DgCRMGroup.DgPostcodeAdmInformationBilling.Name"));
            columns.Add("BillingState", esq.AddColumn("DgSubmission.DgCRMGroup.DgStateAdmInfoBilling.DgERPCode"));
            columns.Add("CRMGroupName", esq.AddColumn("DgSubmission.DgCRMGroup.DgGroupName"));
            columns.Add("OrderIMSIType", esq.AddColumn("DgOrderIMSIType.Name"));
            columns.Add("IdNumber", esq.AddColumn("DgSubmission.DgCRMGroup.DgIdNo1"));

            columns.Add("ShippingAddress", esq.AddColumn("DgSubmission.DgCRMGroup.DgDeliveryaddress"));
            columns.Add("ShippingCity", esq.AddColumn("DgSubmission.DgCRMGroup.DgCityAdmInformationDelivery.Name"));
            columns.Add("ShippingCountry", esq.AddColumn("DgSubmission.DgCRMGroup.DgCountryAdmInformationDelivery.Name"));
            columns.Add("ShippingPostCode", esq.AddColumn("DgSubmission.DgCRMGroup.DgPostcodeAdmInformationDelivery.Name"));
            columns.Add("ShippingState", esq.AddColumn("DgSubmission.DgCRMGroup.DgStateAdmInfoDelivery.DgERPCode"));
            columns.Add("SubscriberType", esq.AddColumn("DgSubmission.DgSubscriberType.Id"));

            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgIsUERP", false));

            return new {
                esq,
                columns
            };
        }

        

        public virtual ERPSalesOrderRequest BuildRequest(EntityCollection entities, Dictionary<string, EntitySchemaQueryColumn> columns)
        {
            var result = new ERPSalesOrderRequest();
            var entity = entities.FirstOrDefault();

            if (entity == null) {
                throw new Exception("No line detail can be processed");
            }

            var dateTimeReleased = entity.GetTypedColumnValue<DateTime>(columns["DateTimeReleased"].Name);
            SONumber = EntityHelper.GetIncrementNumber(UserConnection, "DgSONumberCodeMask", "DgSOLastNumber");
            var subscriberType = entity.GetTypedColumnValue<Guid>(columns["SubscriberType"].Name);
            var idNo = entity.GetTypedColumnValue<string>(columns["IdNumber"].Name);

            var brn = entity.GetTypedColumnValue<string>(columns["BRN"].Name);
            var query = new Select(UserConnection)
                .Column("DgERPCustomerCode").As("ERPCustomerCode")
                .From("DgERPCustomerInfo")
                .Where("DgIdNumber").IsEqual(Column.Parameter(brn)) as Select;
            var erpCustomerCode = string.Empty;
            using (var dbExecutor = UserConnection.EnsureDBConnection())
            {
                using (var dataReader = query.ExecuteReader(dbExecutor))
                {
                    while (dataReader.Read())
                    {
                        erpCustomerCode = dataReader.GetColumnValue<string>("ERPCustomerCode");
                    }
                }
            }

            var shipToContactMedium = new List<ContactMedium> {
                new GeographicAddressContact {
                    type = "GeographicAddressContactMedium",
                    city = entity.GetTypedColumnValue<string>(columns["ShippingCity"].Name),
                    country = "MY",
                    postCode = entity.GetTypedColumnValue<string>(columns["ShippingPostCode"].Name),
                    stateOrProvince = entity.GetTypedColumnValue<string>(columns["ShippingState"].Name),
                    streetName = entity.GetTypedColumnValue<string>(columns["ShippingAddress"].Name),
                    name = entity.GetTypedColumnValue<string>(columns["CRMGroupName"].Name)
                }
            };

            var billToContactMedium = new List<ContactMedium> {
                new GeographicAddressContact {
                    type = "GeographicAddressContactMedium",
                    city = entity.GetTypedColumnValue<string>(columns["BillingCity"].Name),
                    country = "MY",
                    postCode = entity.GetTypedColumnValue<string>(columns["BillingPostCode"].Name),
                    stateOrProvince = entity.GetTypedColumnValue<string>(columns["BillingState"].Name),
                    streetName = entity.GetTypedColumnValue<string>(columns["BillingAddress"].Name),
                    name = entity.GetTypedColumnValue<string>(columns["CRMGroupName"].Name)
                }
            };
            
            result.orderType = "ZOR";
            result.note = new List<Note>
            {
                new Note
                {
                    type = "LongText",
                    id = "ZSRC",
                    text = "NCCF"
                }
            };
            result.relatedParty = new List<SalesOrderRelatedParty> {
                new SalesOrderRelatedParty {
                    role = "SalesOrganization",
                    id = "DT01"
                },
                new SalesOrderRelatedParty {
                    role = "DistributionChannel",
                    id = "EB"
                },
                new SalesOrderRelatedParty {
                    role = "OrganizationDivision",
                    id = "CD"
                },
                new SalesOrderRelatedParty {
                    role = "Customer",
                    id = erpCustomerCode
                },
                new SalesOrderRelatedParty {
                    role = "RE",
                    id = erpCustomerCode,
                    contactMedium = billToContactMedium
                },
                new SalesOrderRelatedParty {
                    role = "WE",
                    id = erpCustomerCode,
                    contactMedium = shipToContactMedium
                }
            };
            result.partyCharacteristic = new List<PartyCharacteristic> {
                new PartyCharacteristic {
                    name = "PurchaseOrderByCustomer",
                    value = SONumber
                },
                new PartyCharacteristic {
                    name = "CustomerPurchaseOrderType",
                    value = subscriberType == SubscriberTypeEnum.CI ? "NCCI" : "NCCO"
                },
                new PartyCharacteristic {
                    name = "CustomerPurchaseOrderDate",
                    value = dateTimeReleased != DateTime.MinValue ? dateTimeReleased.ToString("yyyy-MM-dd HH:mm:ss.fff") : DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd HH:mm:ss.fff")
                },
                new PartyCharacteristic {
                    name = "CustomerPaymentTerms",
                    value = "C000"
                }
            };
            result.requestedCompletionDate = DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd HH:mm:ss.fff");
            result.orderDate = dateTimeReleased != DateTime.MinValue ? dateTimeReleased.AddHours(8).ToString("yyyy-MM-dd HH:mm:ss.fff") : DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd HH:mm:ss.fff");
            result.salesOffice = entity.GetTypedColumnValue<string>(columns["SalesOffice"].Name); 
            result.shippingInstruction = new ShippingInstruction {
                instructionCharacteristic = new List<InstructionCharacteristic> {
                    new InstructionCharacteristic {
                        name = "ShippingCondition",
                        value = "01"
                    }
                }
            };
            result.orderCharacteristic = new List<OrderCharacteristic> {
                new OrderCharacteristic {
                    name = "SalesGroup",
                    value = ""
                },
                new OrderCharacteristic {
                    name = "TransactionCurrency",
                    value = "MYR"
                },
                new OrderCharacteristic {
                    name = "IncotermsClassification",
                    value = "EXW"
                },
                new OrderCharacteristic {
                    name = "IncotermsLocation1",
                    value = "MALAYSIA"
                },
            };
            result.identification = new List<SOIdentification> {
                new SOIdentification {
                    type = "PurchaseOrderByShipToParty",
                    identificationId = subscriberType == SubscriberTypeEnum.CI ? idNo : ""
                }
            };

            result.salesOrderItem = new List<SalesOrderItem>();
            foreach (var line in entities) {
                var salesOrders = GetSalesOrderItem(
                        LineDetailId: line.GetTypedColumnValue<Guid>(columns["LineDetailId"].Name),
                        SubscriberType: subscriberType == SubscriberTypeEnum.CI ? "CI" : "Corporate",
                        IMSIType: line.GetTypedColumnValue<string>(columns["OrderIMSIType"].Name),
                        LineID: line.GetTypedColumnValue<int>(columns["NCCF_LineID"].Name)
                    );
                if (salesOrders != null && salesOrders.Count > 0) {
                    result.salesOrderItem.AddRange(salesOrders);
                }
            }

            return result;
        }
    }

    public class QueryResult
    {
        public Guid lineDetailId { get; set; }
        public DateTime releasedDate { get; set; }
        public Guid feeDetailId { get; set; }
        public string ofsCode { get; set; }
        public string resModeID { get; set; }
        public int lineNumber { get; set; }
        public decimal originalFee { get; set; }
        public string orderIMSIType { get; set; }
    }

    public static class SubscriberTypeEnum
    {
        public static readonly Guid CI = new Guid("5AB1A3D0-5B36-4B9C-9346-5737E5914130");
    }
}
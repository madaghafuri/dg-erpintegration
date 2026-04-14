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
    public class NewCustomer
    {
        protected UserConnection UserConnection;

        public NewCustomer(UserConnection UserConnection)
        {
            this.UserConnection = UserConnection;
        }

        public virtual ERPNewCustomerRequest GetParam(ERPNewCustomerRequest Param)
        {
            if (Param == null) {
                throw new Exception("Param cannot be null or empty");
            }

            if (string.IsNullOrEmpty(Param.group)) {
                throw new Exception("group cannot be null or empty");
            }

            if (string.IsNullOrEmpty(Param.type)) {
                throw new Exception("type cannot be null or empty");
            }

            if (Param.languageAbility == null) {
                throw new Exception("language ability cannot be null or empty");
            }

            if (string.IsNullOrEmpty(Param.tradingName)) {
                throw new Exception("tradingName cannot be null or empty");
            }

            if (Param.identification == null || (Param.identification != null && Param.identification.Count == 0)) {
                throw new Exception("identification cannot be null or empty");
            }

            if (Param.contactMedium == null || (Param.contactMedium != null && Param.contactMedium.Count == 0)) {
                throw new Exception("contact medium cannot be null or empty");
            }

            if (Param.relatedParty == null || (Param.relatedParty != null && Param.relatedParty.Count == 0)) {
                throw new Exception("related party cannot be null or empty");
            }

            if (Param.taxDefinition == null || (Param.taxDefinition != null && Param.taxDefinition.Count == 0)) {
                throw new Exception("tax definition cannot be null or empty");
            }

            return Param;
        }

        public virtual ERPNewCustomerRequest GetParam(Guid SubmissionId)
        {
            var query = BuildQuerySubmission(SubmissionId);
            var param = BuildRequest(query.entities, query.columns);
            return GetParam(param);
        }

        public virtual ERPNewCustomerRequest GetParam(List<Guid> lineDetailIds)
        {
            var query = BuildQueryLineDetail(lineDetailIds);
            var param  = BuildRequest(query.entities, query.columns);
            return GetParam(param);
        }

        protected virtual dynamic BuildQuery()
        {
            var esq = new EntitySchemaQuery(UserConnection.EntitySchemaManager, "DgLineDetail");
            var columns = new Dictionary<string, EntitySchemaQueryColumn>();

            columns.Add("Type", esq.AddColumn("DgSubmission.DgSubscriberType.Name"));
            columns.Add("CRMGroupName", esq.AddColumn("DgSubmission.DgCRMGroup.DgGroupName"));
            columns.Add("DealerName", esq.AddColumn("DgSubmission.DgDealer.DgDealerName"));
            columns.Add("Street", esq.AddColumn("DgSubmission.DgCRMGroup.DgLegalAddress"));
            columns.Add("City", esq.AddColumn("DgSubmission.DgCRMGroup.DgCity.Name"));
            columns.Add("PostCode", esq.AddColumn("DgSubmission.DgCRMGroup.DgPostcode.Name"));
            columns.Add("BillingAddress", esq.AddColumn("DgSubmission.DgCRMGroup.DgBillingAddress"));
            columns.Add("EmailAddress", esq.AddColumn("DgSubmission.DgCRMGroup.DgBillingEmailAddress"));
            columns.Add("DeliveryAddress", esq.AddColumn("DgSubmission.DgCRMGroup.DgDeliveryaddress"));
            columns.Add("PhoneNumber", esq.AddColumn("DgSubmission.DgCRMGroup.DgTelNo"));
            columns.Add("BRN", esq.AddColumn("DgSubmission.DgCRMGroup.DgBRN"));
            columns.Add("TINNumber", esq.AddColumn("DgSubmission.DgCRMGroup.DgTINNumber"));
            columns.Add("SalesOffice", esq.AddColumn("DgSubmission.DgRegion.DgERPCode"));
            columns.Add("StateRegion", esq.AddColumn("DgSubmission.DgCRMGroup.DgState.DgERPCode"));
            columns.Add("IndustrialSegment", esq.AddColumn("DgSubmission.DgCRMGroup.DgIndustrialSegment.DgCode"));
            columns.Add("SST", esq.AddColumn("DgSubmission.DgCRMGroup.DgSST"));

            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgIsUERP", false));

            return new {
                esq,
                columns
            };
        }

        protected virtual dynamic BuildQuerySubmission(Guid SubmissionId)
        {
            var query = BuildQuery();
            EntitySchemaQuery esq = query.esq;
            Dictionary<string, EntitySchemaQueryColumn> columns = query.columns;

            esq.Filters.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "DgSubmission.Id", SubmissionId));
            var entities = esq.GetEntityCollection(UserConnection);

            return new {
                entities,
                columns
            };
        }

        protected virtual dynamic BuildQueryLineDetail(List<Guid> LineDetailIds)
        {
            var query = BuildQuery();
            EntitySchemaQuery esq = query.esq;
            Dictionary<string, EntitySchemaQueryColumn> columns = query.columns;

            var filterLineDetail = new EntitySchemaQueryFilterCollection(esq, LogicalOperationStrict.Or);
            foreach (Guid lineId in LineDetailIds) {
                filterLineDetail.Add(esq.CreateFilterWithParameters(FilterComparisonType.Equal, "Id", lineId));
            }
            esq.Filters.Add(filterLineDetail);
            var entities = esq.GetEntityCollection(UserConnection);

            return new {
                entities,
                columns
            };
        }

        public virtual ERPNewCustomerRequest BuildRequest(EntityCollection entities, Dictionary<string, EntitySchemaQueryColumn> columns)
        {
            var result = new ERPNewCustomerRequest();
            Entity entity = entities.FirstOrDefault();
            if (entity == null) {
                throw new Exception("No line detail can be porcessed");
            }

            string type = entity.GetTypedColumnValue<string>(columns["Type"].Name) == "Corporate" ? "Organization" : "person";
            string name1 = entity.GetTypedColumnValue<string>(columns["CRMGroupName"].Name);
            string streetName = entity.GetTypedColumnValue<string>(columns["Street"].Name);
            string city = entity.GetTypedColumnValue<string>(columns["City"].Name);
            string postCode = entity.GetTypedColumnValue<string>(columns["PostCode"].Name);
            string emailAddress = entity.GetTypedColumnValue<string>(columns["EmailAddress"].Name);
            string phoneNumber = entity.GetTypedColumnValue<string>(columns["PhoneNumber"].Name);
            string BRNCode = entity.GetTypedColumnValue<string>(columns["BRN"].Name);
            string SalesOffice = entity.GetTypedColumnValue<string>(columns["SalesOffice"].Name);
            string state = entity.GetTypedColumnValue<string>(columns["StateRegion"].Name);
            string tin = entity.GetTypedColumnValue<string>(columns["TINNumber"].Name);
            string industrialSegment = entity.GetTypedColumnValue<string>(columns["IndustrialSegment"].Name);
            string group = industrialSegment == "19" ? "ZGOV" : "ZLOC";
            string sst = entity.GetTypedColumnValue<string>(columns["SST"].Name);

            result.group = group;
            result.type = "Organization";
            result.languageAbility = new LanguageAbility {
                languageCode = "EN"
            };
            result.tradingName = name1;
            result.identification = new List<Identification> {
                new Identification {
                    identificationType = "ZNCCF",
                    identificationId = BRNCode
                }
            };
            result.contactMedium = new List<ContactMedium> {
                new GeographicAddressContact {
                    type = "GeographicAddressContactMedium",
                    city = city,
                    country = "MY",
                    language = "EN",
                    postCode = postCode,
                    stateOrProvince = state,
                    streetName = streetName,
                },
                new EmailContact {
                    type = "EmailContactMedium",
                    emailAddress = emailAddress
                },
                new PhoneContact {
                    type = "PhoneContactMedium",
                    phoneNumber = phoneNumber
                }
            };

            result.relatedParty = new List<RelatedParty> {
                new RelatedParty {
                    role = "FLCU00",
                    type = "BusinessPartner",
                    validFor = new ValidFor {
                        startDateTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                        endDateTime = "9999-12-31 23:59:59.000"
                    },
                },
                new RelatedParty {
                    role = "FLCU01",
                    type = "BusinessPartner",
                    validFor = new ValidFor {
                        startDateTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                        endDateTime = "9999-12-31 23:59:59.000"
                    },
                },
                new RelatedParty {
                    type = "Customer",
                    partyCharacteristic = new List<PartyCharacteristic> {
                        new PartyCharacteristic {
                            name = "SearchTerm1",
                            value = BRNCode
                        }
                    }
                },
                new RelatedParty {
                    type = "CustomerSalesArea",
                    partyCharacteristic = new List<PartyCharacteristic> {
                        new PartyCharacteristic {
                            name = "SalesOrganization",
                            value = "DT01"
                        },
                        new PartyCharacteristic {
                            name = "DistributionChannel",
                            value = "CD"
                        },
                        new PartyCharacteristic {
                            name = "Division",
                            value = "CD"
                        },
                        new PartyCharacteristic {
                            name = "SalesOffice",
                            value = SalesOffice
                        },
                        new PartyCharacteristic {
                            name = "SalesGroup",
                            value = "EBS"
                        },
                        new PartyCharacteristic {
                            name = "CustomerGroup",
                            value = "02"
                        },
                        new PartyCharacteristic {
                            name = "Currency",
                            value = "MYR"
                        },
                        new PartyCharacteristic {
                            name = "CustomerAccountAssignmentGroup",
                            value = "02"
                        },
                        new PartyCharacteristic {
                            name = "CustomerPaymentTerms",
                            value = "C000"
                        },
                        new PartyCharacteristic {
                            name = "CustomerPricingProcedure",
                            value = "1"
                        },
                        new PartyCharacteristic {
                            name = "ShippingCondition",
                            value = "01"
                        },
                        new PartyCharacteristic {
                            name = "SupplyingPlant",
                            value = "CM11"
                        },
                        new PartyCharacteristic {
                            name = "IncotermsClassification",
                            value = "EXW"
                        },
                        new PartyCharacteristic {
                            name = "IncotermsLocation1",
                            value = "MALAYSIA"
                        },
                        new PartyCharacteristic {
                            name = "OrderCombinationIsAllowed",
                            value = "false"
                        }
                    },

                },
                new RelatedParty {
                    type = "SalesAreaTax",
                    partyCharacteristic = new List<PartyCharacteristic> {
                        new PartyCharacteristic {
                            name = "DepartureCountry",
                            value = "MY"
                        },
                        new PartyCharacteristic {
                            name = "CustomerTaxCategory",
                            value = "MWST"
                        },
                        new PartyCharacteristic {
                            name = "CustomerTaxClassification",
                            value = "1"
                        }
                    }
                },
                new RelatedParty {
                    type = "Company",
                    id = "DT01",
                    partyCharacteristic = new List<PartyCharacteristic> {
                        new PartyCharacteristic {
                            name = "CompanyCode",
                            value = "DT01"
                        },
                        new PartyCharacteristic {
                            name = "PaymentTerms",
                            value = "C000"
                        },
                        new PartyCharacteristic {
                            name = "ReconciliationAccount",
                            value = "15101020"
                        },
                        new PartyCharacteristic {
                            name = "CashPlanningGroup",
                            value = group == "ZGOV"
                                ? "Z07"
                                : group == "ZLOC"
                                    ? "Z01"
                                    : "Z02"
                        },
                        new PartyCharacteristic {
                            name = "DunningProcedure",
                            value = "ZCD1"
                        },
                    }
                }
            };
            result.taxDefinition = new List<TaxDefinition> {
                new TaxDefinition {
                    taxType = "MY5",
                    id = BRNCode
                }
            };

            if (!string.IsNullOrEmpty(tin)) {
                result.taxDefinition.Add(new TaxDefinition {
                    taxType = "MY0",
                    id = tin
                });
            }

            if (!string.IsNullOrEmpty(sst))
            {
                result.taxDefinition.Add(new TaxDefinition
                {
                    taxType = "MY3",
                    id = sst
                });
            }


            return GetParam(result);
        }
    }
}

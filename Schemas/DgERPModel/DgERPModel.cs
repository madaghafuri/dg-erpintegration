using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DgIntegration.DgERP
{
    public interface IERPResponse {}

    public class ERPSuccessResponse : IERPResponse
    {
        public string id { get; set; }
    }

    public class ERPErrorResponse : IERPResponse
    {
        public string code { get; set; }
        public string message { get; set; }
        public string reason { get; set; }
    }

    public class ERPResponseConverter : JsonConverter
    {
        public bool IsErrorResponse(JObject jObject)
		{
			return jObject.ContainsKey("code") && jObject.ContainsKey("message") && jObject.ContainsKey("reason");
		}
        protected IERPResponse Create(Type objectType, JObject jObject)
        {
            if (IsErrorResponse(jObject)) {
                return new ERPErrorResponse();
            }

            return new ERPSuccessResponse();
        }
        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            JObject jObject = JObject.Load(reader);
            var target = Create(objectType, jObject);
            serializer.Populate(jObject.CreateReader(), target);

            return target;
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            serializer.Serialize(writer, value);
        }

        public override bool CanConvert(Type objectType)
        {
            return typeof(IERPResponse).IsAssignableFrom(objectType);
        }
    }

    #region New Customer
    public class ERPNewCustomerRequest
    {
        public string group { get; set; }
        public string type { get; set; }
        public LanguageAbility languageAbility { get; set; }
        public string tradingName { get; set; }
        public List<Identification> identification { get; set; }
        public List<ContactMedium> contactMedium { get; set; }
        public List<RelatedParty> relatedParty { get; set; }
        public List<TaxDefinition> taxDefinition { get; set; }
    }

    public class LanguageAbility
    {
        public string languageCode { get; set; }
    }

    public class Identification
    {
        public string identificationType { get; set; }
        public string identificationId { get; set; }
    }

    public class ContactMedium
    {
        public string type { get; set; }
    }

    public class GeographicAddressContact : ContactMedium
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string city { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string country { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string language { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string postCode { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string streetName { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string stateOrProvince { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string name { get; set; }
    }

    public class EmailContact : ContactMedium
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string emailAddress { get; set; }
    }

    public class PhoneContact : ContactMedium
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string phoneNumber { get; set; }
    }

    public class ValidFor
    {
        public string startDateTime { get; set; }
        public string endDateTime { get; set; }
    }

    public class RelatedParty
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string role { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string type { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string id { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ValidFor validFor { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<PartyCharacteristic> partyCharacteristic { get; set; }
    }

    public class TaxDefinition
    {
        public string taxType { get; set; }
        public string id { get; set; }
    }

    public class PartyCharacteristic
    {
        public string name { get; set; }
        public string value { get; set; }
    }

    public class ERPNewCustomerRequestConverter : JsonConverter<ERPNewCustomerRequest>
    {
        protected ERPNewCustomerRequest Create(Type objectType, JObject jObject) {
            
            return new ERPNewCustomerRequest();
        }
        public override ERPNewCustomerRequest ReadJson(JsonReader reader, Type objectType, ERPNewCustomerRequest existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            JObject jObject = JObject.Load(reader);
            var target = Create(objectType, jObject);
            serializer.Populate(jObject.CreateReader(), target);

            var contactMediumList = (JArray)jObject["contactMedium"];

            if (contactMediumList != null) {
                target.contactMedium = new List<ContactMedium>();
                foreach (JObject contact in contactMediumList.Cast<JObject>()) {
                    if ((string)contact["type"] == "GeographicAddressContactMedium") {
                        target.contactMedium.Add(new GeographicAddressContact {
                            type = "GeographicAddressContactMedium",
                            city = (string)contact["city"],
                            country = (string)contact["country"],
                            language = (string)contact["language"],
                            postCode = (string)contact["postCode"],
                            stateOrProvince = (string)contact["stateOrProvince"],
                            streetName = (string)contact["streetName"]
                        });
                    } else if ((string)contact["type"] == "EmailContactMedium") {
                        target.contactMedium.Add(new EmailContact {
                            type = "EmailContactMedium",
                            emailAddress = (string)contact["emailAddress"]
                        });
                    } else if ((string)contact["type"] == "PhoneContactMedium") {
                        target.contactMedium.Add(new PhoneContact {
                            type = "PhoneContactMedium",
                            phoneNumber = (string)contact["phoneNumber"]
                        });
                    }
                }
            }

            return target;
        }

        public override void WriteJson(JsonWriter writer, ERPNewCustomerRequest value, JsonSerializer serializer)
        {
            serializer.Serialize(writer, value);
        }
    }

    #endregion

    #region Sales Order

    public class ERPSalesOrderRequest
    {
        public string orderType { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<Note> note { get; set; }
        public List<SalesOrderRelatedParty> relatedParty { get; set; }
        public List<PartyCharacteristic> partyCharacteristic { get; set; }
        public string requestedCompletionDate { get; set; }
        public string orderDate { get; set; }
        public string salesOffice { get; set; }
        public ShippingInstruction shippingInstruction { get; set; }
        public List<OrderCharacteristic> orderCharacteristic { get; set; }
        public List<SalesOrderItem> salesOrderItem { get; set; }
        public List<SOIdentification> identification { get; set; }
    }

    public class SOIdentification
    {
        public string type { get; set; }
        public string identificationId { get; set; }
    }

    public class ShippingInstruction
    {
        public List<InstructionCharacteristic> instructionCharacteristic { get; set; }
    }

    public class InstructionCharacteristic
    {
        public string name { get; set; }
        public string value { get; set; }
    }

    public class SalesOrderRelatedParty
    {
        public string role { get; set; }
        public string id { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<ContactMedium> contactMedium { get; set; }
    }

    public class OrderCharacteristic
    {
        public string name { get; set; }
        public string value { get; set; }
    }

    public class SalesOrderItem
    {
        public string id { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string type { get; set; }
        public List<Note> note { get; set; }
        public Quantity quantity { get; set; }
        public SalesOrderProduct product { get; set; }
        public string productionPlant { get; set; }
        public List<ItemPrice> itemPrice { get; set; }
    }

    public class Note
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string type { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string id { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string text { get; set; }
    }

    public class Quantity
    {
        public int amount { get; set; }
        public string unit { get; set; }
    }

    public class ItemPrice
    {
        public string type { get; set; }
        public string priceType { get; set; }
        public Amount amount { get; set; }
    }

    public class Amount
    {
        public decimal value { get; set; }
        public string unit { get; set; }
    }

    public class SalesProductSpec
    {
        public string id { get; set; }
    }

    public class SalesOrderProduct
    {
        public SalesProductSpec productSpecification { get; set; }
    }

    public class SalesOrderQuantity
    {
        public int amount { get; set; }
    }

    public class SalesOrderItemResponse
    {
        public string id { get; set; }
        public SalesOrderProduct product { get; set; }
        public string orderLineItemNumber { get; set; }
        public SalesOrderQuantity quantity { get; set; }
    }

    public class ERPSalesOrderResponse : IERPResponse
    {
        public string id { get; set; }
        public List<SalesOrderItemResponse> salesOrderItem { get; set; }
    }

    public class ERPSalesOrderResponseConverter: JsonConverter<IERPResponse>
    {
        public bool IsErrorResponse(JObject jObject)
		{
			return jObject.ContainsKey("code") && jObject.ContainsKey("message") && jObject.ContainsKey("reason");
		}
        protected IERPResponse Create(Type objectType, JObject jObject)
        {
            if (IsErrorResponse(jObject)) {
                return new ERPErrorResponse();
            }

            return new ERPSalesOrderResponse();
        } 
        public override IERPResponse ReadJson(JsonReader reader, Type objectType, IERPResponse existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            JObject jObject = JObject.Load(reader);
            var target = Create(objectType, jObject);
            serializer.Populate(jObject.CreateReader(), target);

            return target;
        }

        public override void WriteJson(JsonWriter writer, IERPResponse value, JsonSerializer serializer)
        {
            serializer.Serialize(writer, value);
        }
    }

    public class ERPSalesOrderRequestConverter : JsonConverter<ERPSalesOrderRequest>
    {
        protected ERPSalesOrderRequest Create(Type objectType, JObject jObject) {
            
            return new ERPSalesOrderRequest();
        }
        public override ERPSalesOrderRequest ReadJson(JsonReader reader, Type objectType, ERPSalesOrderRequest existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            JObject jObject = JObject.Load(reader);
            var target = Create(objectType, jObject);
            serializer.Populate(jObject.CreateReader(), target);

            var relatedPartyList = (JArray)jObject["relatedParty"];

            if (relatedPartyList != null) {
                var relatedPartyIndex = 0;
                foreach (JObject relatedParty in relatedPartyList.Cast<JObject>()) {
                    var contactMedium = (JArray)relatedParty["contactMedium"];
                    var targetContactMedium = target.relatedParty[relatedPartyIndex].contactMedium;
                    if (targetContactMedium != null && targetContactMedium.Count > 0) {
                        target.relatedParty[relatedPartyIndex].contactMedium = new List<ContactMedium>();
                    }
                    if (contactMedium != null) {
                        foreach (JObject contact in contactMedium.Cast<JObject>()) {
                            if ((string)contact["type"] == "GeographicAddressContactMedium") {
                                target.relatedParty[relatedPartyIndex].contactMedium.Add(new GeographicAddressContact {
                                    type = "GeographicAddressContactMedium",
                                    city = (string)contact["city"],
                                    country = (string)contact["country"],
                                    language = (string)contact["language"],
                                    postCode = (string)contact["postCode"],
                                    stateOrProvince = (string)contact["stateOrProvince"],
                                    streetName = (string)contact["streetName"],
                                    name = (string)contact["name"]
                                });
                            } else if ((string)contact["type"] == "EmailContactMedium") {
                                target.relatedParty[relatedPartyIndex].contactMedium.Add(new EmailContact {
                                    type = "EmailContactMedium",
                                    emailAddress = (string)contact["emailAddress"]
                                });
                            } else if ((string)contact["type"] == "PhoneContactMedium") {
                                target.relatedParty[relatedPartyIndex].contactMedium.Add(new PhoneContact {
                                    type = "PhoneContactMedium",
                                    phoneNumber = (string)contact["phoneNumber"]
                                });
                            }
                        }
                    }
                    relatedPartyIndex++;
                }
            }

            return target;
        }

        public override void WriteJson(JsonWriter writer, ERPSalesOrderRequest value, JsonSerializer serializer)
        {
            serializer.Serialize(writer, value);
        }
    }

    #endregion

    #region Cancel Order

    public class ERPCancelOrderRequest
    {
        public List<CancelOrderItem> salesOrderItem { get; set; }
    }

    public class CancelOrderItem
    {
        public string id { get; set; }
        public string cancellationReason { get; set; }
    }

    public class ERPCancelOrderResponseConverter : JsonConverter<IERPResponse>
    {
        public bool IsErrorResponse(JObject jObject)
		{
			return jObject.ContainsKey("code") && jObject.ContainsKey("message") && jObject.ContainsKey("reason");
		}
        protected IERPResponse Create(Type objectType, JObject jObject)
        {
            if (IsErrorResponse(jObject)) {
                return new ERPErrorResponse();
            }

            return null;
        }
        public override IERPResponse ReadJson(JsonReader reader, Type objectType, IERPResponse existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null || reader.TokenType == JsonToken.None) {
                return default;
            }

            JObject jObject = JObject.Load(reader);
            var target = Create(objectType, jObject);
            serializer.Populate(jObject.CreateReader(), target);

            return target;
        }

        public override void WriteJson(JsonWriter writer, IERPResponse value, JsonSerializer serializer)
        {
            serializer.Serialize(writer, value);
        }
    }

    #endregion
}
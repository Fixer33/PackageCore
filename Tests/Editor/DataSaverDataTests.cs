using Core.Services.DataSaving;
using Core.Services.DataSaving.SerializedValueTypes;
using NUnit.Framework;

namespace Core.Editor.Tests
{
    public class DataSaverDataTests
    {
        [Test]
        public void RoundTrip_KeepsKnownRecords()
        {
            var data = new DataSaverData();
            data.Set("T", "bool", new SerializedBool { Value = true });
            var loaded = DataSaverData.Deserialize(data.Serialize());

            Assert.AreEqual(1, loaded.Data.Count);
            Assert.IsTrue(((SerializedBool)loaded.Get("T", "bool")).Value);
        }

        [Test]
        public void Deserialize_UnknownType_IsDroppedAndNextSerializeDoesNotThrow()
        {
            const string json = "{\"Data\":[" +
                "{\"KeyType\":\"T\",\"KeyValue\":\"gone\",\"Type\":\"Does.Not.Exist\",\"Data\":\"x\"}," +
                "{\"KeyType\":\"T\",\"KeyValue\":\"kept\",\"Type\":\"Core.Services.DataSaving.SerializedValueTypes.SerializedBool\",\"Data\":\"True\"}]}";

            var loaded = DataSaverData.Deserialize(json);

            Assert.AreEqual(1, loaded.Data.Count);
            Assert.IsNull(loaded.Get("T", "gone"));
            Assert.DoesNotThrow(() => loaded.Serialize());
        }

        [Test]
        public void Deserialize_TypeThatIsNotASerializedValue_IsDropped()
        {
            const string json = "{\"Data\":[{\"KeyType\":\"T\",\"KeyValue\":\"k\",\"Type\":\"System.String\",\"Data\":\"x\"}]}";
            var loaded = DataSaverData.Deserialize(json);
            Assert.AreEqual(0, loaded.Data.Count);
            Assert.DoesNotThrow(() => loaded.Serialize());
        }

        [TestCase("")]
        [TestCase("{}")]
        [TestCase("not json")]
        public void Deserialize_EmptyOrBroken_GivesEmptyData(string json)
        {
            var loaded = DataSaverData.Deserialize(json);
            Assert.AreEqual(0, loaded.Data.Count);
        }
    }
}

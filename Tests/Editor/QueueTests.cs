using System.Collections.Generic;
using NUnit.Framework;

namespace KenChanTools.Builder.Tests
{
    public class QueueTests
    {
        [Test]
        public void Order_StartsWithCurrentDevice()
        {
            var order = LocalBuildQueue.Order(new[] { "Android", "Windows", "Web", "iOS" }, "Web");
            CollectionAssert.AreEqual(new[] { "Web", "Android", "Windows", "iOS" }, order);
        }

        [Test]
        public void Order_KeepsColumnOrderWhenCurrentNotChecked()
        {
            var order = LocalBuildQueue.Order(new[] { "Android", "iOS" }, "Windows");
            CollectionAssert.AreEqual(new[] { "Android", "iOS" }, order);
            CollectionAssert.AreEqual(new[] { "Android" }, LocalBuildQueue.Order(new[] { "Android" }, null));
        }

        [Test]
        public void CancelWaiting_OnlyAffectsWaiting()
        {
            var q = new LocalBuildQueue
            {
                items = new List<QueueItem>
                {
                    new QueueItem { deviceId = "Web", state = ItemState.Running },
                    new QueueItem { deviceId = "Android", state = ItemState.Waiting },
                    new QueueItem { deviceId = "iOS", state = ItemState.Waiting },
                },
            };
            Assert.IsFalse(q.CancelWaiting("Web"));
            Assert.IsTrue(q.CancelWaiting("Android"));
            Assert.AreEqual(ItemState.Canceled, q.items[1].state);
            Assert.AreEqual("iOS", q.NextWaiting.deviceId);
            q.CancelAllWaiting("中止した");
            Assert.IsNull(q.NextWaiting);
            Assert.AreEqual(ItemState.Running, q.items[0].state);
        }
    }
}

using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Xunit;

namespace Prep.Dynamics.Plugins.Tests
{
    public class FollowUpTaskTests
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);

        private static PluginTestContext PostOperation(string message, decimal newValue, decimal? oldValue)
        {
            var t = new PluginTestContext { MessageName = message, Stage = 40, Mode = 1 };
            var post = PluginTestContext.Opportunity(t.PrimaryEntityId, newValue, null, "ACME — 50 лицензий");
            post["ownerid"] = new EntityReference("systemuser", Guid.NewGuid());
            t.PostEntityImages[OpportunityFollowUpTaskCreator.PostImageName] = post;
            if (oldValue.HasValue)
            {
                t.PreEntityImages[OpportunityFollowUpTaskCreator.PreImageName] =
                    PluginTestContext.Opportunity(t.PrimaryEntityId, oldValue.Value);
            }
            return t;
        }

        private static OpportunityFollowUpTaskCreator Plugin(string config = null) =>
            new OpportunityFollowUpTaskCreator(config, null) { UtcNow = () => Now };

        [Fact]
        public void Creates_task_when_big_opportunity_is_created()
        {
            var t = PostOperation("Create", 20000m, null);
            Plugin().Execute(t.Build());

            var task = Assert.Single(t.Service.Created);
            Assert.Equal("task", task.LogicalName);
            Assert.Equal(OpportunityFollowUpTaskCreator.TaskSubject, task["subject"]);
            Assert.Equal(t.PrimaryEntityId, task.GetAttributeValue<EntityReference>("regardingobjectid").Id);
            Assert.Equal(Now.AddDays(2), task["scheduledend"]);
            Assert.Equal("systemuser", task.GetAttributeValue<EntityReference>("ownerid").LogicalName);
        }

        [Fact]
        public void Creates_task_when_update_crosses_threshold()
        {
            var t = PostOperation("Update", 12000m, 8000m);
            Plugin().Execute(t.Build());
            Assert.Single(t.Service.Created);
        }

        [Fact]
        public void No_task_when_value_was_already_above_threshold()
        {
            // 15 000 → 18 000: порог уже был пройден раньше, вторую задачу не плодим.
            var t = PostOperation("Update", 18000m, 15000m);
            Plugin().Execute(t.Build());
            Assert.Empty(t.Service.Created);
            Assert.Empty(t.Service.Queries); // даже не ходили в базу
        }

        [Fact]
        public void No_task_for_small_opportunity()
        {
            var t = PostOperation("Create", 500m, null);
            Plugin().Execute(t.Build());
            Assert.Empty(t.Service.Created);
        }

        [Fact]
        public void No_duplicate_when_open_task_exists()
        {
            var t = PostOperation("Update", 12000m, 8000m);
            t.Service.RetrieveMultipleResult = new EntityCollection(new[] { new Entity("task", Guid.NewGuid()) });
            Plugin().Execute(t.Build());

            Assert.Empty(t.Service.Created);
            var q = Assert.IsType<QueryExpression>(Assert.Single(t.Service.Queries));
            Assert.Equal("task", q.EntityName);
        }

        [Fact]
        public void Skips_on_depth_greater_than_one()
        {
            var t = PostOperation("Create", 20000m, null);
            t.Depth = 2;
            Plugin().Execute(t.Build());
            Assert.Empty(t.Service.Created);
        }

        [Fact]
        public void Clear_error_when_PostImage_is_not_registered()
        {
            var t = PostOperation("Create", 20000m, null);
            t.PostEntityImages.Clear();
            var ex = Assert.Throws<InvalidPluginExecutionException>(() => Plugin().Execute(t.Build()));
            Assert.Contains("PostImage", ex.Message);
        }

        [Fact]
        public void Ignores_other_entities()
        {
            var t = PostOperation("Create", 20000m, null);
            t.PrimaryEntityName = "lead";
            Plugin().Execute(t.Build());
            Assert.Empty(t.Service.Created);
        }
    }
}

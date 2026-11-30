using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Moq;

namespace Prep.Dynamics.Plugins.Tests
{
    /// <summary>Собирает строки trace, чтобы в тестах видеть, что писал плагин.</summary>
    public class FakeTracing : ITracingService
    {
        public List<string> Lines { get; } = new List<string>();
        public void Trace(string format, params object[] args) => Lines.Add(string.Format(format, args));
    }

    /// <summary>Минимальный IOrganizationService: запоминает Create, отдаёт заданный результат RetrieveMultiple.</summary>
    public class FakeOrganizationService : IOrganizationService
    {
        public List<Entity> Created { get; } = new List<Entity>();
        public List<QueryBase> Queries { get; } = new List<QueryBase>();
        public EntityCollection RetrieveMultipleResult { get; set; } = new EntityCollection();

        public Guid Create(Entity entity) { Created.Add(entity); return Guid.NewGuid(); }
        public EntityCollection RetrieveMultiple(QueryBase query) { Queries.Add(query); return RetrieveMultipleResult; }
        public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet) => throw new NotSupportedException();
        public void Update(Entity entity) => throw new NotSupportedException();
        public void Delete(string entityName, Guid id) => throw new NotSupportedException();
        public OrganizationResponse Execute(OrganizationRequest request) => throw new NotSupportedException();
        public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => throw new NotSupportedException();
        public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => throw new NotSupportedException();
    }

    /// <summary>Строит IServiceProvider так же, как его отдаёт Dataverse плагину.</summary>
    public class PluginTestContext
    {
        public string MessageName { get; set; } = "Update";
        public string PrimaryEntityName { get; set; } = "opportunity";
        public int Stage { get; set; } = 20;
        public int Mode { get; set; } = 0;
        public int Depth { get; set; } = 1;
        public Guid PrimaryEntityId { get; set; } = Guid.NewGuid();
        public Guid UserId { get; set; } = Guid.NewGuid();
        public ParameterCollection InputParameters { get; } = new ParameterCollection();
        public EntityImageCollection PreEntityImages { get; } = new EntityImageCollection();
        public EntityImageCollection PostEntityImages { get; } = new EntityImageCollection();

        public FakeTracing Tracing { get; } = new FakeTracing();
        public FakeOrganizationService Service { get; } = new FakeOrganizationService();

        public IServiceProvider Build()
        {
            var ctx = new Mock<IPluginExecutionContext>();
            ctx.SetupGet(c => c.MessageName).Returns(MessageName);
            ctx.SetupGet(c => c.PrimaryEntityName).Returns(PrimaryEntityName);
            ctx.SetupGet(c => c.Stage).Returns(Stage);
            ctx.SetupGet(c => c.Mode).Returns(Mode);
            ctx.SetupGet(c => c.Depth).Returns(Depth);
            ctx.SetupGet(c => c.PrimaryEntityId).Returns(PrimaryEntityId);
            ctx.SetupGet(c => c.UserId).Returns(UserId);
            ctx.SetupGet(c => c.CorrelationId).Returns(Guid.NewGuid());
            ctx.SetupGet(c => c.InputParameters).Returns(InputParameters);
            ctx.SetupGet(c => c.PreEntityImages).Returns(PreEntityImages);
            ctx.SetupGet(c => c.PostEntityImages).Returns(PostEntityImages);

            var factory = new Mock<IOrganizationServiceFactory>();
            factory.Setup(f => f.CreateOrganizationService(It.IsAny<Guid?>())).Returns(Service);

            var sp = new Mock<IServiceProvider>();
            sp.Setup(s => s.GetService(typeof(ITracingService))).Returns(Tracing);
            sp.Setup(s => s.GetService(typeof(IPluginExecutionContext))).Returns(ctx.Object);
            sp.Setup(s => s.GetService(typeof(IOrganizationServiceFactory))).Returns(factory.Object);
            return sp.Object;
        }

        public static Entity Opportunity(Guid id, decimal? value = null, string description = null, string name = null)
        {
            var e = new Entity("opportunity", id);
            if (value.HasValue) e["estimatedvalue"] = new Money(value.Value);
            if (description != null) e["description"] = description;
            if (name != null) e["name"] = name;
            return e;
        }
    }
}

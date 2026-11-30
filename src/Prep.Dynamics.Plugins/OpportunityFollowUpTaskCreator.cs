using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Prep.Dynamics.Plugins
{
    /// <summary>
    /// Шаги: Create и Update, opportunity, PostOperation (40), Asynchronous.
    /// Для Update: Filtering attributes = estimatedvalue, PreImage "PreImage" (estimatedvalue).
    /// Для обоих: PostImage "PostImage" (name, estimatedvalue, ownerid).
    /// Unsecure configuration (необязательно): "threshold=10000".
    ///
    /// Правило: когда сделка впервые достигает порога (создана сразу крупной
    /// или выросла через порог), создаём владельцу задачу «Проверить крупную сделку»
    /// со сроком через 2 дня. Дубли не создаём: если открытая задача с той же
    /// темой уже висит на сделке, ничего не делаем.
    /// </summary>
    public class OpportunityFollowUpTaskCreator : IPlugin
    {
        public const string PreImageName = "PreImage";
        public const string PostImageName = "PostImage";
        public const string TaskSubject = "Проверить крупную сделку";

        private readonly decimal _threshold;

        public OpportunityFollowUpTaskCreator()
            : this(null, null)
        {
        }

        public OpportunityFollowUpTaskCreator(string unsecureConfig, string secureConfig)
        {
            _threshold = PluginSettings.ParseThreshold(unsecureConfig);
        }

        // Время вынесено в свойство, чтобы тесты не зависели от текущих часов.
        public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

        public void Execute(IServiceProvider serviceProvider)
        {
            if (serviceProvider == null)
            {
                throw new InvalidPluginExecutionException("Не передан IServiceProvider.");
            }

            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            tracing.Trace("Start {0}: Message={1}, Stage={2}, Mode={3}, Depth={4}",
                nameof(OpportunityFollowUpTaskCreator), context.MessageName, context.Stage, context.Mode, context.Depth);

            bool isCreate = string.Equals(context.MessageName, "Create", StringComparison.OrdinalIgnoreCase);
            bool isUpdate = string.Equals(context.MessageName, "Update", StringComparison.OrdinalIgnoreCase);
            if ((!isCreate && !isUpdate)
                || !string.Equals(context.PrimaryEntityName, "opportunity", StringComparison.OrdinalIgnoreCase))
            {
                tracing.Trace("Пропуск: не Create/Update opportunity.");
                return;
            }

            // Защита от цепочек: задачу создаём только из действия пользователя или потока,
            // а не из другого плагина, который сам что-то обновил.
            if (context.Depth > 1)
            {
                tracing.Trace("Пропуск: Depth={0}.", context.Depth);
                return;
            }

            if (context.PostEntityImages == null || !context.PostEntityImages.Contains(PostImageName))
            {
                throw new InvalidPluginExecutionException(
                    "Шаг зарегистрирован без PostImage \"" + PostImageName + "\" — проверьте регистрацию.");
            }

            Entity post = context.PostEntityImages[PostImageName];
            decimal newValue = post.GetAttributeValue<Money>("estimatedvalue")?.Value ?? 0m;
            decimal oldValue = 0m;
            if (isUpdate && context.PreEntityImages != null && context.PreEntityImages.Contains(PreImageName))
            {
                oldValue = context.PreEntityImages[PreImageName].GetAttributeValue<Money>("estimatedvalue")?.Value ?? 0m;
            }

            bool crossedThreshold = newValue >= _threshold && oldValue < _threshold;
            tracing.Trace("old={0}, new={1}, threshold={2}, crossed={3}", oldValue, newValue, _threshold, crossedThreshold);
            if (!crossedThreshold)
            {
                return;
            }

            // Работаем от имени пользователя, который вызвал операцию (права учитываются).
            IOrganizationService service = factory.CreateOrganizationService(context.UserId);

            if (HasOpenFollowUpTask(service, context.PrimaryEntityId))
            {
                tracing.Trace("Открытая задача уже есть — дубль не создаём.");
                return;
            }

            string name = post.GetAttributeValue<string>("name") ?? "(без названия)";
            var task = new Entity("task")
            {
                ["subject"] = TaskSubject,
                ["description"] = "Сделка \"" + name + "\" достигла суммы " + newValue.ToString("0.##")
                                  + ". Проверьте условия и следующий шаг с клиентом.",
                ["regardingobjectid"] = new EntityReference("opportunity", context.PrimaryEntityId),
                ["scheduledend"] = UtcNow().AddDays(2),
                ["prioritycode"] = new OptionSetValue(2) // High
            };

            var owner = post.GetAttributeValue<EntityReference>("ownerid");
            if (owner != null)
            {
                task["ownerid"] = owner;
            }

            Guid taskId = service.Create(task);
            tracing.Trace("Создана задача {0}.", taskId);
        }

        private static bool HasOpenFollowUpTask(IOrganizationService service, Guid opportunityId)
        {
            var query = new QueryExpression("task")
            {
                ColumnSet = new ColumnSet("activityid"),
                TopCount = 1
            };
            query.Criteria.AddCondition("regardingobjectid", ConditionOperator.Equal, opportunityId);
            query.Criteria.AddCondition("subject", ConditionOperator.Equal, TaskSubject);
            query.Criteria.AddCondition("statecode", ConditionOperator.Equal, 0); // Open

            return service.RetrieveMultiple(query).Entities.Count > 0;
        }
    }
}

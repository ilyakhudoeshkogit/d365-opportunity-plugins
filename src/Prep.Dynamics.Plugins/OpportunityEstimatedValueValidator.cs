using System;
using Microsoft.Xrm.Sdk;

namespace Prep.Dynamics.Plugins
{
    /// <summary>
    /// Шаг: Update, opportunity, PreOperation (20), Synchronous.
    /// Filtering attributes: estimatedvalue.
    /// PreImage "PreImage": estimatedvalue, description, name.
    /// Unsecure configuration (необязательно): "threshold=10000".
    ///
    /// Правило: если ожидаемая сумма выросла и стала не меньше порога,
    /// а поле description пустое — сохранение запрещаем.
    /// </summary>
    public class OpportunityEstimatedValueValidator : IPlugin
    {
        public const string PreImageName = "PreImage";
        private readonly decimal _threshold;

        public OpportunityEstimatedValueValidator()
            : this(null, null)
        {
        }

        // Такой конструктор Dataverse вызывает сам и передаёт конфигурацию шага.
        public OpportunityEstimatedValueValidator(string unsecureConfig, string secureConfig)
        {
            _threshold = PluginSettings.ParseThreshold(unsecureConfig);
        }

        public decimal Threshold => _threshold;

        public void Execute(IServiceProvider serviceProvider)
        {
            if (serviceProvider == null)
            {
                throw new InvalidPluginExecutionException("Не передан IServiceProvider.");
            }

            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            tracing.Trace("Start {0}: Message={1}, Entity={2}, Stage={3}, Depth={4}, Corr={5}",
                nameof(OpportunityEstimatedValueValidator), context.MessageName,
                context.PrimaryEntityName, context.Stage, context.Depth, context.CorrelationId);

            if (!string.Equals(context.MessageName, "Update", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(context.PrimaryEntityName, "opportunity", StringComparison.OrdinalIgnoreCase))
            {
                tracing.Trace("Пропуск: не Update opportunity.");
                return;
            }

            if (context.Depth > 1)
            {
                tracing.Trace("Пропуск: Depth={0}.", context.Depth);
                return;
            }

            if (!context.InputParameters.Contains("Target")
                || !(context.InputParameters["Target"] is Entity target))
            {
                tracing.Trace("В InputParameters нет Target.");
                return;
            }

            if (!target.Contains("estimatedvalue") || target["estimatedvalue"] == null)
            {
                tracing.Trace("estimatedvalue в Target нет — фильтр не должен был пустить шаг.");
                return;
            }

            decimal newValue = target.GetAttributeValue<Money>("estimatedvalue")?.Value ?? 0m;
            if (newValue < 0m)
            {
                throw new InvalidPluginExecutionException(
                    "Ожидаемая сумма сделки не может быть отрицательной.");
            }

            Entity preImage = null;
            if (context.PreEntityImages != null && context.PreEntityImages.Contains(PreImageName))
            {
                preImage = context.PreEntityImages[PreImageName];
            }
            else
            {
                tracing.Trace("Предупреждение: PreImage не зарегистрирован.");
            }

            decimal oldValue = preImage?.GetAttributeValue<Money>("estimatedvalue")?.Value ?? 0m;

            // Description могли поменять в том же Save — сначала Target, потом PreImage.
            string description = target.Contains("description")
                ? target.GetAttributeValue<string>("description")
                : preImage?.GetAttributeValue<string>("description");

            tracing.Trace("Opportunity {0}: old={1}, new={2}, threshold={3}",
                target.Id, oldValue, newValue, _threshold);

            if (newValue > oldValue && newValue >= _threshold && string.IsNullOrWhiteSpace(description))
            {
                tracing.Trace("Отказ: сумма выросла до {0} без description.", newValue);
                throw new InvalidPluginExecutionException(
                    "При увеличении ожидаемой суммы до " + _threshold.ToString("0")
                    + " или выше заполните поле Description — краткое пояснение для менеджера.");
            }

            tracing.Trace("Валидация пройдена.");
        }
    }
}

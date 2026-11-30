using Microsoft.Xrm.Sdk;
using Xunit;

namespace Prep.Dynamics.Plugins.Tests
{
    public class ValidatorTests
    {
        private static PluginTestContext UpdateWith(decimal newValue, string newDescription, decimal? oldValue, string oldDescription)
        {
            var t = new PluginTestContext();
            t.InputParameters["Target"] = PluginTestContext.Opportunity(t.PrimaryEntityId, newValue, newDescription);
            if (oldValue.HasValue || oldDescription != null)
            {
                t.PreEntityImages[OpportunityEstimatedValueValidator.PreImageName] =
                    PluginTestContext.Opportunity(t.PrimaryEntityId, oldValue, oldDescription, "ACME");
            }
            return t;
        }

        [Fact]
        public void Blocks_increase_over_threshold_without_description()
        {
            var t = UpdateWith(15000m, null, 5000m, null);
            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => new OpportunityEstimatedValueValidator().Execute(t.Build()));
            Assert.Contains("Description", ex.Message);
        }

        [Fact]
        public void Allows_when_description_is_filled_in_same_save()
        {
            var t = UpdateWith(15000m, "клиент расширил заказ", 5000m, null);
            new OpportunityEstimatedValueValidator().Execute(t.Build());
            Assert.Contains("Валидация пройдена.", t.Tracing.Lines);
        }

        [Fact]
        public void Allows_when_description_already_exists_in_PreImage()
        {
            // Классическая ошибка — смотреть только Target. Тут пояснение было раньше.
            var t = UpdateWith(15000m, null, 5000m, "пояснение было раньше");
            new OpportunityEstimatedValueValidator().Execute(t.Build());
        }

        [Fact]
        public void Allows_decrease_even_without_description()
        {
            var t = UpdateWith(12000m, null, 20000m, null);
            new OpportunityEstimatedValueValidator().Execute(t.Build());
        }

        [Fact]
        public void Blocks_negative_value()
        {
            var t = UpdateWith(-1m, "x", 5000m, null);
            Assert.Throws<InvalidPluginExecutionException>(
                () => new OpportunityEstimatedValueValidator().Execute(t.Build()));
        }

        [Fact]
        public void Skips_when_called_from_another_plugin_depth_2()
        {
            var t = UpdateWith(15000m, null, 5000m, null);
            t.Depth = 2;
            new OpportunityEstimatedValueValidator().Execute(t.Build());
            Assert.Contains("Пропуск: Depth=2.", t.Tracing.Lines);
        }

        [Fact]
        public void Threshold_from_unsecure_config_is_used()
        {
            var t = UpdateWith(15000m, null, 5000m, null);
            // Порог поднят до 50 000 — 15 000 уже не требует пояснения.
            new OpportunityEstimatedValueValidator("threshold=50000", null).Execute(t.Build());
        }

        [Theory]
        [InlineData(null, 10000)]
        [InlineData("", 10000)]
        [InlineData("threshold=abc", 10000)]
        [InlineData("threshold=-5", 10000)]
        [InlineData("threshold=25000.50", 25000.50)]
        [InlineData("foo=1; threshold = 7000", 7000)]
        public void ParseThreshold_falls_back_to_default(string config, double expected)
        {
            Assert.Equal((decimal)expected, PluginSettings.ParseThreshold(config));
        }
    }
}

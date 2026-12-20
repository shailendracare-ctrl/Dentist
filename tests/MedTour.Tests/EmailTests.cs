using MedTour.Web.Services;

namespace MedTour.Tests;

public class EmailTests
{
    [Fact]
    public async Task Demo_addresses_stay_in_the_outbox_and_real_ones_are_sent()
    {
        var outbox = new OutboxEmailSender(TimeProvider.System);
        var real = new OutboxEmailSender(TimeProvider.System);
        var sender = new DemoAwareEmailSender(outbox, real);

        await sender.SendAsync("patient@medtour.test", "s", "b");
        await sender.SendAsync("someone@example.com", "s", "b");

        Assert.Equal("patient@medtour.test", Assert.Single(outbox.Messages).To);
        Assert.Equal("someone@example.com", Assert.Single(real.Messages).To);
    }
}

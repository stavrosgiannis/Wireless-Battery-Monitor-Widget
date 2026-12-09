using Wireless_Battery_Monitor_Widget.Services.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class BluetoothNameRedactionTests
{
    [Theory]
    [InlineData("Anna's AirPods", "‹Name›'s AirPods")]
    [InlineData("Anna’s AirPods Pro", "‹Name›’s AirPods Pro")]
    [InlineData("iPhone von Anna", "iPhone von ‹Name›")]
    [InlineData("Galaxy Buds of Max Mustermann", "Galaxy Buds of ‹Name›")]
    [InlineData("Casque de Marie", "Casque de ‹Name›")]
    public void Person_names_are_replaced(string name, string expected)
    {
        Assert.Equal(expected, BluetoothInventory.RedactPersonalName(name));
    }

    [Theory]
    [InlineData("MX Master 3S")]
    [InlineData("WH-1000XM5")]
    [InlineData("Xbox Wireless Controller")]
    [InlineData("")]
    public void Product_names_stay_as_they_are(string name)
    {
        Assert.Equal(name, BluetoothInventory.RedactPersonalName(name));
    }
}

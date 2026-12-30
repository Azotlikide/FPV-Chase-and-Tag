using FPVChaseAndTag.Core.Profiles;

partial class Program
{
    static void DroneProfileNamesRequireModelCharacter()
    {
        foreach (var rejected in new string?[]
                 {
                     null, string.Empty, "*", "-", "+", "•", "_", ".", "Rookie", " rookie ",
                 })
        {
            Assert.False(DroneProfileDisplayName.IsPlausible(rejected));
        }

        foreach (var accepted in new[]
        {
            "1",
            "2.5",
            "Freestyle",
            "X-Class",
            "5 inch Freestyle",
            "Air 65 II Champion",
            "2.5\" Kayou Mini",
            "Mobula8",
        })
        {
            Assert.True(DroneProfileDisplayName.IsPlausible(accepted));
        }
    }
}

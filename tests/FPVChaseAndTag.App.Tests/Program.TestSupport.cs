using FPVChaseAndTag.App;
using FPVChaseAndTag.App.Gameplay;
using FPVChaseAndTag.App.Infrastructure;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Core.Gameplay;
using FPVChaseAndTag.Core.Timing;
using FPVChaseAndTag.Installation;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Persistence;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media.Imaging;

partial class Program
{
    static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                _ = Application.Current ?? new Application();
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw failure;
        }
    }

    static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
        }
    }

    static void Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }
        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    static int FindJpegFrameOffset(ReadOnlySpan<byte> bytes)
    {
        var offset = 2;
        while (offset + 4 < bytes.Length)
        {
            if (bytes[offset] != 0xFF)
            {
                throw new InvalidOperationException("Invalid JPEG marker sequence.");
            }
            var marker = bytes[offset + 1];
            if (marker is 0xC0 or 0xC2)
            {
                return offset + 2;
            }
            var length = (bytes[offset + 2] << 8) | bytes[offset + 3];
            if (length < 2)
            {
                throw new InvalidOperationException("Invalid JPEG segment length.");
            }
            offset += 2 + length;
        }
        throw new InvalidOperationException("JPEG frame header was not found.");
    }

    static string TestLocalize(string key) => key switch
    {
        "MatchVictoryTitle" => "You win!",
        "MatchDefeatTitle" => "You lose!",
        "MatchDrawTitle" => "Draw",
        "MatchStartGo" => "GO!",
        "ReadyForRematch" => "Ready for rematch",
        "Rematch" => "Rematch",
        "Ready" => "Ready",
        "NotReady" => "Not ready",
        "HunterRole" => "Hunter",
        "RunnerRole" => "Runner",
        "InfectionRoundComplete" => "Round complete",
        "InfectionRoundIndicatorFormat" => "Round {0} / {1}",
        "InfectionRoundProgressFormat" => "Round {0} of {1}",
        "InfectionContinue" => "Continue",
        "InfectionPreparingNextRound" => "Preparing next round…",
        _ => key,
    };

}

using XRay.Office.Core.Formats;
using Shouldly;
using Xunit;

namespace XRay.Office.Core.Tests;

public class Base64TextTests
{
    /// <summary>The same bytes whatever the unused bits of the last symbol hold.</summary>
    [Theory]
    [InlineData("QQ==")]
    [InlineData("QR==")]
    [InlineData(" Q\nf==\n")]
    public void UnusedBitsAreIgnored(string text) => Base64Text.Decode(text).ShouldBe("A"u8.ToArray());

    [Theory]
    [InlineData("QUI=")]
    [InlineData("QUL=")]
    public void UnusedBitsAreIgnoredWithOnePaddingCharacter(string text) => Base64Text.Decode(text).ShouldBe("AB"u8.ToArray());

    [Theory]
    [InlineData("Q")]
    [InlineData("Q===")]
    [InlineData("*Q==")]
    public void WhatIsNotBase64IsRefused(string text) => Should.Throw<FormatException>(() => Base64Text.Decode(text));
}

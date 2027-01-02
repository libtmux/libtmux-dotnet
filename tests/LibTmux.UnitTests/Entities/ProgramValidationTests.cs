namespace LibTmux.UnitTests.Entities;

public sealed class ProgramValidationTests
{
    [Fact]
    public void Arguments_are_passed_to_tmux_word_for_word_after_the_option_terminator()
    {
        var options = new ProgramOptions("printf", ["%s\n", "two words", "$HOME", string.Empty, "ends;"])
        {
            StartDirectory = "/srv/work",
            Environment = new Dictionary<string, string> { ["LT_NAME"] = "a value;" },
        };

        Assert.Equal(
            [
                "respawn-pane", "-k", "-c", "/srv/work", "-e", "LT_NAME=a value;", "--",
                "printf", "%s\n", "two words", "$HOME", string.Empty, "ends;",
            ],
            OwnedProgram.BuildRespawnArguments(options));
    }

    [Fact]
    public void A_program_without_arguments_is_started_without_a_shell()
    {
        Assert.Equal(
            ["respawn-pane", "-k", "--", "/usr/bin/env", "/opt/my tool"],
            OwnedProgram.BuildRespawnArguments(new ProgramOptions("/opt/my tool")));
    }

    [Fact]
    public void A_dash_named_program_without_arguments_is_refused_with_the_way_to_name_it()
    {
        ArgumentException refusal = Assert.Throws<ArgumentException>(() => new ProgramOptions("-tool"));

        Assert.Contains("./-tool", refusal.Message, StringComparison.Ordinal);
        Assert.Equal(["-tool", "now"], OwnedProgram.BuildRespawnArguments(new ProgramOptions("-tool", ["now"])).Skip(3));
    }

    [Fact]
    public void A_variable_tmux_sets_itself_is_set_after_it()
    {
        var environment = new Dictionary<string, string>
        {
            ["LT_NAME"] = "a value",
            ["PATH"] = "/opt/a b",
            ["SHELL"] = "/opt/sh",
        };

        Assert.Equal(
            [
                "respawn-pane", "-k", "-e", "LT_NAME=a value", "--",
                "/usr/bin/env", "PATH=/opt/a b", "SHELL=/opt/sh", "tool", "now",
            ],
            OwnedProgram.BuildRespawnArguments(new ProgramOptions("tool", ["now"]) { Environment = environment }));
        ArgumentException refusal = Assert.Throws<ArgumentException>(
            () => new ProgramOptions("./a=b", ["now"]) { Environment = environment });
        Assert.Contains("PATH", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_program_named_like_a_variable_is_refused_only_without_arguments()
    {
        ArgumentException refusal = Assert.Throws<ArgumentException>(() => new ProgramOptions("./a=b"));

        Assert.Contains("'='", refusal.Message, StringComparison.Ordinal);
        Assert.Equal(["./a=b", "now"], OwnedProgram.BuildRespawnArguments(new ProgramOptions("./a=b", ["now"])).Skip(3));
    }

    [Fact]
    public void A_value_after_an_option_that_takes_one_is_not_read_as_options()
    {
        string[] sent = TargetedCommandArguments.Target(
            ["respawn-pane", "-k", "-e", "-trace=on", "--", "env"], "%1", "ce");

        Assert.Equal(["respawn-pane", "-t", "%1", "-k", "-e", "-trace=on", "--", "env"], sent);

        // Where the command is not known the word is still refused, and a
        // target option is refused wherever it stands.
        Assert.Throws<ArgumentException>(
            () => TargetedCommandArguments.Target(["respawn-pane", "-k", "-e", "-trace=on"], "%1", string.Empty));
        Assert.Throws<ArgumentException>(
            () => TargetedCommandArguments.Target(["respawn-pane", "-e", "A=1", "-t", "%2"], "%1", "ce"));
        Assert.Throws<ArgumentException>(
            () => TargetedCommandArguments.Target(["respawn-pane", "-kt", "%2"], "%1", "ce"));
    }

    [Fact]
    public void Options_are_checked_when_they_are_set()
    {
        var options = new ProgramOptions("true");

        Assert.Throws<ArgumentException>(() => new ProgramOptions(" "));
        Assert.Throws<ArgumentException>(() => new ProgramOptions("a\0b"));
        Assert.Throws<ArgumentException>(() => new ProgramOptions("true", ["a\0b"]));
        Assert.Throws<ArgumentNullException>(() => new ProgramOptions("true", [null!]));
        Assert.Throws<ArgumentException>(() => options with { StartDirectory = string.Empty });
        Assert.Throws<ArgumentException>(
            () => options with { Environment = new Dictionary<string, string> { ["A=B"] = "c" } });
        Assert.Throws<ArgumentException>(
            () => options with { Environment = new Dictionary<string, string> { [string.Empty] = "c" } });
        Assert.Throws<ArgumentOutOfRangeException>(() => options with { Width = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => options with { Height = 10_001 });
        Assert.Throws<ArgumentOutOfRangeException>(() => options with { MaxOutputLines = 1001 });
        Assert.Throws<ArgumentOutOfRangeException>(() => options with { MaxOutputBytes = 0 });
        Assert.Equal((80, 24, 1000, 65_536), (options.Width, options.Height, options.MaxOutputLines, options.MaxOutputBytes));
    }

    [Fact]
    public void Options_keep_their_own_copy_of_what_they_were_given()
    {
        string[] arguments = ["one"];
        var environment = new Dictionary<string, string> { ["LT_NAME"] = "before" };
        var options = new ProgramOptions("true", arguments) { Environment = environment };

        arguments[0] = "changed";
        environment["LT_NAME"] = "after";

        Assert.Equal(["one"], options.Arguments);
        Assert.Equal("before", options.Environment["LT_NAME"]);
    }

    [Theory]
    [InlineData("15", "TERM")]
    [InlineData("9", "KILL")]
    [InlineData("1", "HUP")]
    [InlineData("TERM", "TERM")]
    [InlineData("term", "TERM")]
    [InlineData("10", "10")]
    [InlineData("USR1", "USR1")]
    public void A_signal_is_named_whether_tmux_prints_its_number_or_its_name(string reported, string expected) =>
        Assert.Equal(expected, OwnedProgram.SignalName(reported));

    [Fact]
    public void Output_byte_bounds_count_separators_and_keep_a_utf8_scalar_tail()
    {
        // "ab\n" (3 bytes) + "cd" (2 bytes) = 5 bytes; a 4-byte budget keeps "b" + "\n" + "cd".
        (IReadOnlyList<string> lines, int omittedLines, int omittedBytes) =
            Pane.BoundOutput(["ab", "cd"], maxLines: 10, maxBytes: 4);
        Assert.Equal(["b", "cd"], lines);
        Assert.Equal((0, 1), (omittedLines, omittedBytes));

        // U+00E9 (2 UTF-8 bytes) stays whole when the remaining budget is 3 bytes.
        (IReadOnlyList<string> accented, int accentedLines, int accentedBytes) =
            Pane.BoundOutput(["x\u00e9"], maxLines: 10, maxBytes: 2);
        Assert.Equal(["\u00e9"], accented);
        Assert.Equal((0, 1), (accentedLines, accentedBytes));

        // A combining mark (U+0301, 2 UTF-8 bytes) can be separated from its base letter.
        (IReadOnlyList<string> split, _, _) =
            Pane.BoundOutput(["e\u0301"], maxLines: 10, maxBytes: 2);
        Assert.Equal(["\u0301"], split);

        // An astral scalar (U+1F600, 4 UTF-8 bytes) is never split into an unpaired surrogate.
        (IReadOnlyList<string> emoji, int emojiLines, int emojiBytes) =
            Pane.BoundOutput(["\U0001f600"], maxLines: 10, maxBytes: 3);
        Assert.Empty(emoji);
        Assert.Equal((1, 4), (emojiLines, emojiBytes));
    }
}

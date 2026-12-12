using LibTmux.Internal;

namespace LibTmux.UnitTests.Materialization;

public sealed class FormatProjectionTests
{
    [Fact]
    public void Object_projection_preserves_the_tmux_wire_names()
    {
        string[] expected =
        [
            "active_window_index", "alternate_saved_x", "alternate_saved_y", "bracket_paste_flag",
            "buffer_name", "buffer_sample", "buffer_size", "client_activity", "client_cell_height",
            "client_cell_width", "client_control_mode", "client_created", "client_discarded",
            "client_flags", "client_height", "client_key_table", "client_last_session",
            "client_mode_format", "client_name", "client_pid", "client_prefix", "client_readonly",
            "client_session", "client_termfeatures", "client_termname", "client_termtype", "client_tty",
            "client_uid", "client_user", "client_utf8", "client_width", "client_written",
            "command_list_alias", "command_list_name", "command_list_usage", "config_files",
            "copy_cursor_line", "copy_cursor_word", "copy_cursor_x", "copy_cursor_y", "current_file",
            "cursor_character", "cursor_flag", "cursor_x", "cursor_y", "history_bytes", "history_limit",
            "history_size", "insert_flag", "keypad_cursor_flag", "keypad_flag", "last_window_index",
            "line", "mouse_all_flag", "mouse_any_flag", "mouse_button_flag", "mouse_sgr_flag",
            "mouse_standard_flag", "next_session_id", "origin_flag", "pane_active", "pane_at_bottom",
            "pane_at_left", "pane_at_right", "pane_at_top", "pane_bg", "pane_bottom",
            "pane_current_command", "pane_current_path", "pane_dead", "pane_dead_signal",
            "pane_dead_status", "pane_dead_time", "pane_fg", "pane_flags", "pane_floating_flag",
            "pane_format", "pane_height", "pane_id", "pane_in_mode", "pane_index", "pane_input_off",
            "pane_last", "pane_left", "pane_marked", "pane_marked_set", "pane_mode", "pane_path",
            "pane_pb_progress", "pane_pb_state", "pane_pid", "pane_pipe", "pane_pipe_pid", "pane_right",
            "pane_search_string", "pane_start_command", "pane_start_path", "pane_synchronized",
            "pane_tabs", "pane_title", "pane_top", "pane_tty", "pane_width", "pane_x", "pane_y",
            "pane_z", "pane_zoomed_flag", "pid", "scroll_position", "scroll_region_lower",
            "scroll_region_upper", "search_match", "selection_end_x", "selection_end_y",
            "selection_start_x", "selection_start_y", "session_activity", "session_alerts",
            "session_attached", "session_attached_list", "session_created", "session_format",
            "session_group", "session_group_attached", "session_group_attached_list",
            "session_group_list", "session_group_many_attached", "session_group_size", "session_grouped",
            "session_id", "session_last_attached", "session_many_attached", "session_marked",
            "session_name", "session_path", "session_stack", "session_windows", "socket_path",
            "start_time", "synchronized_output_flag", "uid", "user", "version", "window_active",
            "window_active_clients", "window_active_clients_list", "window_active_sessions",
            "window_active_sessions_list", "window_activity", "window_activity_flag", "window_bell_flag",
            "window_bigger", "window_cell_height", "window_cell_width", "window_end_flag",
            "window_flags", "window_format", "window_height", "window_id", "window_index",
            "window_last_flag", "window_layout", "window_linked", "window_linked_sessions",
            "window_linked_sessions_list", "window_marked_flag", "window_name", "window_offset_x",
            "window_offset_y", "window_panes", "window_raw_flags", "window_silence_flag",
            "window_stack_index", "window_start_flag", "window_visible_layout", "window_width",
            "window_zoomed_flag", "wrap_flag",
        ];

        Assert.Equal(expected, FormatCatalog.ObjProjection
            .Select(static field => field.WireName)
            .Order(StringComparer.Ordinal));
        Assert.Equal(TmuxVersion.Parse("3.3"), FormatCatalog.GetMinimumTmuxVersion("pane_dead_signal"));
        Assert.Equal("session_id", ServerProjection.Descriptor.ChildIdAttribute);
        Assert.Equal("server_", ServerProjection.Descriptor.FormatterPrefix);
    }

    private static readonly string[] EntityListCommands =
    [
        "list-sessions",
        "list-windows",
        "list-panes",
    ];

    [Fact]
    public void Obj_projection_covers_every_catalogued_scope()
    {
        Dictionary<string, int> counts = FormatCatalog.ObjProjection
            .SelectMany(static field => field.Scopes, static (field, scope) => scope)
            .GroupBy(static scope => scope, StringComparer.Ordinal)
            .ToDictionary(
                static group => group.Key,
                static group => group.Count(),
                StringComparer.Ordinal);

        Assert.Equal(178, FormatCatalog.ObjProjection.Count);
        Assert.Equal(9, counts["universal"]);
        Assert.Equal(23, counts["session"]);
        Assert.Equal(34, counts["window"]);
        Assert.Equal(70, counts["pane"]);
        Assert.Equal(25, counts["client"]);
        Assert.Equal(3, counts["buffer"]);
        Assert.Equal(9, counts["event"]);
        Assert.Equal(5, counts["context"]);
    }

    [Theory]
    [InlineData("3.3a", 125)]
    [InlineData("3.6", 125)]
    [InlineData("3.7a", 136)]
    [InlineData("3.7b", 136)]
    public void Entity_list_commands_gate_fields_by_version(string version, int expected)
    {
        foreach (string listCommand in EntityListCommands)
        {
            FormatProjection projection = FormatProjection.Create(
                listCommand,
                TmuxVersion.Parse(version));

            Assert.Equal(expected, projection.Fields.Count);
            Assert.Equal(expected, projection.FramedFieldCount);
        }
    }

    [Theory]
    [InlineData("3.3a", 150)]
    [InlineData("3.6", 150)]
    [InlineData("3.7a", 161)]
    public void Client_listing_adds_client_scope_fields(string version, int expected)
    {
        FormatProjection projection = FormatProjection.Create(
            "list-clients",
            TmuxVersion.Parse(version));

        Assert.Equal(expected, projection.Fields.Count);
    }

    [Fact]
    public void Version_gates_exclude_unregistered_tokens()
    {
        FormatProjection oldest = FormatProjection.Create(
            "list-panes",
            TmuxVersion.Parse("3.3a"));
        FormatProjection newest = FormatProjection.Create(
            "list-panes",
            TmuxVersion.Parse("3.7b"));

        Assert.True(oldest.Contains("pane_dead_signal"));
        Assert.False(oldest.Contains("bracket_paste_flag"));
        Assert.True(newest.Contains("pane_dead_signal"));
        Assert.True(newest.Contains("bracket_paste_flag"));
    }

    [Fact]
    public void Context_and_event_tokens_never_reach_a_list_template()
    {
        FormatProjection projection = FormatProjection.Create(
            "list-clients",
            TmuxVersion.Parse("3.7b"));

        Assert.False(projection.Contains("search_match"));
        Assert.False(projection.Contains("mouse_x"));
        Assert.DoesNotContain("search_match", projection.Template, StringComparison.Ordinal);
    }

    [Fact]
    public void Template_expands_each_field_exactly_once()
    {
        FormatProjection projection = FormatProjection.Create(
            "list-sessions",
            TmuxVersion.Parse("3.7b"));

        // A byte-count prefix would expand every field a second time, and a
        // field that moved in between would announce one length and then
        // render another, desynchronising the rest of the row.
        Assert.DoesNotContain("#{n:", projection.Template, StringComparison.Ordinal);
        Assert.All(
            projection.Fields,
            field =>
            {
                string once = $"#{{{field.WireName}}}";
                Assert.Contains(
                    $"{once}{FormatProjection.RowSeparator}",
                    projection.Template,
                    StringComparison.Ordinal);
                Assert.Equal(
                    1,
                    projection.Template.Split(once, StringSplitOptions.None).Length - 1);
            });
    }

    [Fact]
    public void Template_stays_clear_of_the_tmux_command_ceiling()
    {
        // tmux caps a whole command at MAX_IMSGSIZE (16 KiB), and the template
        // shares that budget with the generation guard wrapped around every
        // entity command. list-clients projects the most fields.
        foreach (string listCommand in EntityListCommands.Append("list-clients"))
        {
            FormatProjection projection = FormatProjection.Create(
                listCommand,
                TmuxVersion.Parse("3.7b"));

            Assert.True(
                projection.Template.Length < 8192,
                $"{listCommand} template is {projection.Template.Length} bytes");
        }
    }
}

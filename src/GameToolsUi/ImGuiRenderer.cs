/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using System.Runtime.InteropServices;
using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;
using NumericsVector2 = System.Numerics.Vector2;

namespace GameToolsUi;

/// <summary>
/// Integrates ImGui.NET input and draw data with the MonoGame rendering pipeline.
/// </summary>
internal sealed class ImGuiRenderer : IDisposable
{
    private static readonly IReadOnlyDictionary<Keys, ImGuiKey> KeyMap = new Dictionary<Keys, ImGuiKey>
    {
        [Keys.Tab] = ImGuiKey.Tab,
        [Keys.Left] = ImGuiKey.LeftArrow,
        [Keys.Right] = ImGuiKey.RightArrow,
        [Keys.Up] = ImGuiKey.UpArrow,
        [Keys.Down] = ImGuiKey.DownArrow,
        [Keys.PageUp] = ImGuiKey.PageUp,
        [Keys.PageDown] = ImGuiKey.PageDown,
        [Keys.Home] = ImGuiKey.Home,
        [Keys.End] = ImGuiKey.End,
        [Keys.Insert] = ImGuiKey.Insert,
        [Keys.Delete] = ImGuiKey.Delete,
        [Keys.Back] = ImGuiKey.Backspace,
        [Keys.Space] = ImGuiKey.Space,
        [Keys.Enter] = ImGuiKey.Enter,
        [Keys.Escape] = ImGuiKey.Escape,
        [Keys.A] = ImGuiKey.A,
        [Keys.C] = ImGuiKey.C,
        [Keys.O] = ImGuiKey.O,
        [Keys.S] = ImGuiKey.S,
        [Keys.V] = ImGuiKey.V,
        [Keys.X] = ImGuiKey.X,
        [Keys.Y] = ImGuiKey.Y,
        [Keys.Z] = ImGuiKey.Z,
    };

    private readonly Game _game;
    private readonly GraphicsDevice _graphicsDevice;
    private readonly BasicEffect _effect;
    private readonly RasterizerState _rasterizerState;
    private readonly Queue<char> _inputCharacters = new();
    private readonly Dictionary<nint, Texture2D> _textures = new();
    private readonly nint _context;

    private DynamicVertexBuffer? _vertexBuffer;
    private DynamicIndexBuffer? _indexBuffer;
    private int _vertexBufferSize;
    private int _indexBufferSize;
    private int _scrollWheelValue;
    private nint _nextTextureId = 1;
    private bool _disposed;

    /// <summary>
    /// Initializes a new ImGui renderer for the specified MonoGame instance.
    /// </summary>
    /// <param name="game">The game that provides the window and graphics device.</param>
    public ImGuiRenderer(Game game)
    {
        _game = game;
        _graphicsDevice = game.GraphicsDevice;

        _context = ImGui.CreateContext();
        ImGui.SetCurrentContext(_context);

        var io = ImGui.GetIO();
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;
        io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;

        ConfigureStyle();

        _effect = new BasicEffect(_graphicsDevice)
        {
            TextureEnabled = true,
            VertexColorEnabled = true,
            World = Matrix.Identity,
            View = Matrix.Identity,
        };

        _rasterizerState = new RasterizerState
        {
            CullMode = CullMode.None,
            ScissorTestEnable = true,
        };

        RebuildFontAtlas();

        game.Window.TextInput += OnTextInput;
    }

    /// <summary>
    /// Updates ImGui input state and begins a new UI frame.
    /// </summary>
    /// <param name="gameTime">Timing information for the current frame.</param>
    public void BeginLayout(GameTime gameTime)
    {
        ImGui.SetCurrentContext(_context);
        UpdateInput(gameTime);
        ImGui.NewFrame();
    }

    /// <summary>
    /// Ends the current UI frame and submits its draw data to MonoGame.
    /// </summary>
    public void EndLayout()
    {
        ImGui.SetCurrentContext(_context);
        ImGui.Render();
        RenderDrawData(ImGui.GetDrawData());
    }

    /// <summary>
    /// Releases the ImGui context and all graphics resources owned by the renderer.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _game.Window.TextInput -= OnTextInput;
        _vertexBuffer?.Dispose();
        _indexBuffer?.Dispose();
        _effect.Dispose();
        _rasterizerState.Dispose();

        foreach (var texture in _textures.Values)
        {
            texture.Dispose();
        }

        ImGui.DestroyContext(_context);
        _disposed = true;
    }

    /// <summary>
    /// Applies the visual style used by the editor UI.
    /// </summary>
    private static void ConfigureStyle()
    {
        ImGui.StyleColorsDark();
        var style = ImGui.GetStyle();
        style.WindowRounding = 2f;
        style.FrameRounding = 3f;
        style.GrabRounding = 3f;
        style.WindowBorderSize = 1f;
        style.FramePadding = new NumericsVector2(8f, 5f);
        style.ItemSpacing = new NumericsVector2(8f, 6f);
    }

    /// <summary>
    /// Builds the default ImGui font atlas and uploads it to a MonoGame texture.
    /// </summary>
    private unsafe void RebuildFontAtlas()
    {
        var io = ImGui.GetIO();
        io.Fonts.AddFontDefault();
        io.Fonts.GetTexDataAsRGBA32(out byte* pixels, out var width, out var height, out _);

        var data = new byte[width * height * 4];
        Marshal.Copy((nint)pixels, data, 0, data.Length);

        var texture = new Texture2D(_graphicsDevice, width, height, false, SurfaceFormat.Color);
        texture.SetData(data);

        var textureId = BindTexture(texture);
        io.Fonts.SetTexID(textureId);
        io.Fonts.ClearTexData();
    }

    /// <summary>
    /// Registers a MonoGame texture for use by ImGui draw commands.
    /// </summary>
    /// <param name="texture">The texture to register.</param>
    /// <returns>The texture identifier assigned to the texture.</returns>
    internal nint BindTexture(Texture2D texture)
    {
        ArgumentNullException.ThrowIfNull(texture);

        var id = _nextTextureId++;
        _textures.Add(id, texture);
        return id;
    }

    /// <summary>
    /// Removes a texture registration without disposing the texture.
    /// </summary>
    /// <param name="textureId">The texture identifier to remove.</param>
    internal void UnbindTexture(nint textureId)
    {
        _textures.Remove(textureId);
    }

    /// <summary>
    /// Replaces the texture assigned to an existing ImGui texture identifier.
    /// </summary>
    /// <param name="textureId">The texture identifier to update.</param>
    /// <param name="texture">The replacement texture.</param>
    internal void ReplaceTexture(nint textureId, Texture2D texture)
    {
        ArgumentNullException.ThrowIfNull(texture);

        if (!_textures.ContainsKey(textureId))
        {
            throw new ArgumentException("The texture identifier is not registered.", nameof(textureId));
        }

        _textures[textureId] = texture;
    }

    /// <summary>
    /// Transfers the current keyboard, mouse, text, and timing state to ImGui.
    /// </summary>
    /// <param name="gameTime">Timing information for the current frame.</param>
    private void UpdateInput(GameTime gameTime)
    {
        var io = ImGui.GetIO();
        var viewport = _graphicsDevice.Viewport;
        io.DisplaySize = new NumericsVector2(viewport.Width, viewport.Height);
        io.DisplayFramebufferScale = NumericsVector2.One;
        io.DeltaTime = Math.Max((float)gameTime.ElapsedGameTime.TotalSeconds, 1f / 1000f);

        var mouse = Mouse.GetState(_game.Window);
        io.AddMousePosEvent(mouse.X, mouse.Y);
        io.AddMouseButtonEvent(0, mouse.LeftButton == ButtonState.Pressed);
        io.AddMouseButtonEvent(1, mouse.RightButton == ButtonState.Pressed);
        io.AddMouseButtonEvent(2, mouse.MiddleButton == ButtonState.Pressed);
        io.AddMouseWheelEvent(0f, (mouse.ScrollWheelValue - _scrollWheelValue) / 120f);
        _scrollWheelValue = mouse.ScrollWheelValue;

        var keyboard = Keyboard.GetState();
        foreach (var (key, imGuiKey) in KeyMap)
        {
            io.AddKeyEvent(imGuiKey, keyboard.IsKeyDown(key));
        }

        io.AddKeyEvent(ImGuiKey.ModCtrl, keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl));
        io.AddKeyEvent(ImGuiKey.ModShift, keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift));
        io.AddKeyEvent(ImGuiKey.ModAlt, keyboard.IsKeyDown(Keys.LeftAlt) || keyboard.IsKeyDown(Keys.RightAlt));
        io.AddKeyEvent(ImGuiKey.ModSuper, keyboard.IsKeyDown(Keys.LeftWindows) || keyboard.IsKeyDown(Keys.RightWindows));

        lock (_inputCharacters)
        {
            while (_inputCharacters.TryDequeue(out var character))
            {
                io.AddInputCharacter(character);
            }
        }
    }

    /// <summary>
    /// Queues a text-input character for processing during the next ImGui frame.
    /// </summary>
    /// <param name="sender">The object that raised the text-input event.</param>
    /// <param name="eventArgs">The text-input event data.</param>
    private void OnTextInput(object? sender, TextInputEventArgs eventArgs)
    {
        lock (_inputCharacters)
        {
            _inputCharacters.Enqueue(eventArgs.Character);
        }
    }

    /// <summary>
    /// Converts ImGui command lists into MonoGame buffers and renders them.
    /// </summary>
    /// <param name="drawData">The ImGui draw data generated for the current frame.</param>
    private void RenderDrawData(ImDrawDataPtr drawData)
    {
        if (drawData.CmdListsCount == 0 || drawData.DisplaySize.X <= 0f || drawData.DisplaySize.Y <= 0f)
        {
            return;
        }

        EnsureBuffers(drawData.TotalVtxCount, drawData.TotalIdxCount);

        var vertices = new VertexPositionColorTexture[drawData.TotalVtxCount];
        var indices = new ushort[drawData.TotalIdxCount];
        var vertexOffset = 0;
        var indexOffset = 0;

        for (var listIndex = 0; listIndex < drawData.CmdListsCount; listIndex++)
        {
            var commandList = drawData.CmdLists[listIndex];

            for (var i = 0; i < commandList.VtxBuffer.Size; i++)
            {
                var source = commandList.VtxBuffer[i];
                vertices[vertexOffset + i] = new VertexPositionColorTexture(
                    new Microsoft.Xna.Framework.Vector3(source.pos.X, source.pos.Y, 0f),
                    new XnaColor(source.col),
                    new XnaVector2(source.uv.X, source.uv.Y));
            }

            for (var i = 0; i < commandList.IdxBuffer.Size; i++)
            {
                indices[indexOffset + i] = commandList.IdxBuffer[i];
            }

            vertexOffset += commandList.VtxBuffer.Size;
            indexOffset += commandList.IdxBuffer.Size;
        }

        _vertexBuffer!.SetData(vertices, 0, vertices.Length, SetDataOptions.Discard);
        _indexBuffer!.SetData(indices, 0, indices.Length, SetDataOptions.Discard);

        var previousBlendState = _graphicsDevice.BlendState;
        var previousDepthStencilState = _graphicsDevice.DepthStencilState;
        var previousRasterizerState = _graphicsDevice.RasterizerState;
        var previousSamplerState = _graphicsDevice.SamplerStates[0];
        var previousScissorRectangle = _graphicsDevice.ScissorRectangle;

        _graphicsDevice.BlendState = BlendState.NonPremultiplied;
        _graphicsDevice.DepthStencilState = DepthStencilState.None;
        _graphicsDevice.RasterizerState = _rasterizerState;
        _graphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;
        _graphicsDevice.SetVertexBuffer(_vertexBuffer);
        _graphicsDevice.Indices = _indexBuffer;

        _effect.Projection = Matrix.CreateOrthographicOffCenter(
            drawData.DisplayPos.X,
            drawData.DisplayPos.X + drawData.DisplaySize.X,
            drawData.DisplayPos.Y + drawData.DisplaySize.Y,
            drawData.DisplayPos.Y,
            -1f,
            1f);

        var globalVertexOffset = 0;
        var globalIndexOffset = 0;

        for (var listIndex = 0; listIndex < drawData.CmdListsCount; listIndex++)
        {
            var commandList = drawData.CmdLists[listIndex];

            for (var commandIndex = 0; commandIndex < commandList.CmdBuffer.Size; commandIndex++)
            {
                var command = commandList.CmdBuffer[commandIndex];
                if (command.UserCallback != nint.Zero || !_textures.TryGetValue(command.TextureId, out var texture))
                {
                    continue;
                }

                var clip = command.ClipRect;
                var clipLeft = Math.Max(0, (int)(clip.X - drawData.DisplayPos.X));
                var clipTop = Math.Max(0, (int)(clip.Y - drawData.DisplayPos.Y));
                var clipRight = Math.Min(_graphicsDevice.Viewport.Width, (int)(clip.Z - drawData.DisplayPos.X));
                var clipBottom = Math.Min(_graphicsDevice.Viewport.Height, (int)(clip.W - drawData.DisplayPos.Y));

                if (clipRight <= clipLeft || clipBottom <= clipTop)
                {
                    continue;
                }

                _graphicsDevice.ScissorRectangle = new Rectangle(
                    clipLeft,
                    clipTop,
                    clipRight - clipLeft,
                    clipBottom - clipTop);
                _effect.Texture = texture;

                foreach (var pass in _effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _graphicsDevice.DrawIndexedPrimitives(
                        PrimitiveType.TriangleList,
                        globalVertexOffset + (int)command.VtxOffset,
                        (int)command.IdxOffset + globalIndexOffset,
                        (int)command.ElemCount / 3);
                }
            }

            globalVertexOffset += commandList.VtxBuffer.Size;
            globalIndexOffset += commandList.IdxBuffer.Size;
        }

        _graphicsDevice.BlendState = previousBlendState;
        _graphicsDevice.DepthStencilState = previousDepthStencilState;
        _graphicsDevice.RasterizerState = previousRasterizerState;
        _graphicsDevice.SamplerStates[0] = previousSamplerState;
        _graphicsDevice.ScissorRectangle = previousScissorRectangle;
    }

    /// <summary>
    /// Ensures that the dynamic vertex and index buffers can hold the current frame.
    /// </summary>
    /// <param name="vertexCount">The required number of vertices.</param>
    /// <param name="indexCount">The required number of indices.</param>
    private void EnsureBuffers(int vertexCount, int indexCount)
    {
        if (_vertexBuffer is null || vertexCount > _vertexBufferSize)
        {
            _vertexBuffer?.Dispose();
            _vertexBufferSize = Math.Max(vertexCount, _vertexBufferSize * 2 + 5000);
            _vertexBuffer = new DynamicVertexBuffer(
                _graphicsDevice,
                VertexPositionColorTexture.VertexDeclaration,
                _vertexBufferSize,
                BufferUsage.WriteOnly);
        }

        if (_indexBuffer is null || indexCount > _indexBufferSize)
        {
            _indexBuffer?.Dispose();
            _indexBufferSize = Math.Max(indexCount, _indexBufferSize * 2 + 10000);
            _indexBuffer = new DynamicIndexBuffer(
                _graphicsDevice,
                IndexElementSize.SixteenBits,
                _indexBufferSize,
                BufferUsage.WriteOnly);
        }
    }
}

// Keyboard-interactive support added for NCURITY Terminal.
// RFC 4256. Uses Tmds.Ssh packet helpers. Does not implement SSH cryptography.

using Microsoft.Extensions.Logging;

namespace Tmds.Ssh;

partial class UserAuthentication
{
    public sealed class KeyboardInteractiveAuth
    {
        public static async Task<AuthResult> TryAuthenticate(
            KeyboardInteractiveCredential credential,
            UserAuthContext context,
            SshConnectionInfo connectionInfo,
            ILogger<SshClient> logger,
            ConnectCancellation connectCancellation)
        {
            CancellationToken ct = connectCancellation.Token;
            context.StartAuth(AlgorithmNames.KeyboardInteractive);

            {
                using var request = CreateKeyboardInteractiveRequest(context.SequencePool, context.UserName);
                await context.SendPacketAsync(request.Move(), ct).ConfigureAwait(false);
            }

            while (true)
            {
                Packet response = await context.ReceivePacketAsync(ct).ConfigureAwait(false);
                try
                {
                    MessageId messageId = response.MessageId!.Value;
                    if (messageId == MessageId.SSH_MSG_USERAUTH_SUCCESS ||
                        messageId == MessageId.SSH_MSG_USERAUTH_FAILURE)
                    {
                        return context.AuthResult;
                    }

                    if (messageId != MessageId.SSH_MSG_USERAUTH_INFO_REQUEST)
                    {
                        ThrowHelper.ThrowProtocolUnexpectedMessageId(messageId);
                    }

                    var challenge = ParseInfoRequest(response);
                    var promptContext = new KeyboardInteractiveContext(
                        connectionInfo,
                        challenge.Name,
                        challenge.Instruction,
                        challenge.Prompts,
                        connectCancellation);

                    promptContext.SuspendConnectTimeout();
                    IReadOnlyList<string>? answers;
                    try
                    {
                        answers = await credential.PromptAsync(promptContext, ct).ConfigureAwait(false);
                    }
                    finally
                    {
                        promptContext.ResumeConnectTimeout();
                    }

                    if (answers is null)
                    {
                        context.SetFailed();
                        return AuthResult.Skipped;
                    }

                    if (answers.Count != challenge.Prompts.Count)
                    {
                        context.SetFailed();
                        return AuthResult.Failure;
                    }

                    using var infoResponse = CreateInfoResponse(context.SequencePool, answers);
                    await context.SendPacketAsync(infoResponse.Move(), ct).ConfigureAwait(false);
                }
                finally
                {
                    response.Dispose();
                }
            }
        }

        private static Packet CreateKeyboardInteractiveRequest(SequencePool sequencePool, string userName)
        {
            using var packet = sequencePool.RentPacket();
            var writer = packet.GetWriter();
            writer.WriteMessageId(MessageId.SSH_MSG_USERAUTH_REQUEST);
            writer.WriteString(userName);
            writer.WriteString("ssh-connection");
            writer.WriteString("keyboard-interactive");
            writer.WriteString("");
            writer.WriteString("");
            return packet.Move();
        }

        private static (string Name, string Instruction, List<KeyboardInteractivePrompt> Prompts) ParseInfoRequest(ReadOnlyPacket packet)
        {
            var reader = packet.GetReader();
            reader.ReadMessageId(MessageId.SSH_MSG_USERAUTH_INFO_REQUEST);
            string name = reader.ReadUtf8String();
            string instruction = reader.ReadUtf8String();
            reader.SkipString();
            uint count = reader.ReadUInt32();
            var prompts = new List<KeyboardInteractivePrompt>((int)count);
            for (uint i = 0; i < count; i++)
            {
                string request = reader.ReadUtf8String();
                bool echo = reader.ReadBoolean();
                prompts.Add(new KeyboardInteractivePrompt(request, echo));
            }
            reader.ReadEnd();
            return (name, instruction, prompts);
        }

        private static Packet CreateInfoResponse(SequencePool sequencePool, IReadOnlyList<string> answers)
        {
            using var packet = sequencePool.RentPacket();
            var writer = packet.GetWriter();
            writer.WriteMessageId(MessageId.SSH_MSG_USERAUTH_INFO_RESPONSE);
            writer.WriteUInt32(answers.Count);
            foreach (var answer in answers)
            {
                writer.WriteString(answer ?? "");
            }
            return packet.Move();
        }
    }
}

namespace ASB.Application
{
    /// <summary>
    /// Server with a savegame that can be downloaded with FTP.
    /// </summary>
    public sealed class SavegameServer
    {
        public string Name { get; set; }

        /// <summary>
        /// e.g. "ftps://example.com:21/SavedArks/TheIsland*.ark". With "*" the newest file that fits is used.
        /// </summary>
        public string Address { get; set; }
        public string User { get; set; }

        /// <summary>
        /// Encrypted by Windows, so only this user on this computer can read it. Empty: the user is asked each time.
        /// </summary>
        public string Password { get; set; }

        /// <summary>
        /// Fingerprint of a certificate the user trusts although it's not confirmed by an authority. Many rented servers have one.
        /// </summary>
        public string TrustedCertificate { get; set; }
    }
}

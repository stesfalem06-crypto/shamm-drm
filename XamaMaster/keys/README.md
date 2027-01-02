# Meta signing key

`DEV-PLACEHOLDER-meta-signing.pem` is a development placeholder. It is not a production secret.

Xama Master signs `.shammmeta` billing fields with an ECDSA P-256 key. X Seller embeds only the matching public key.

Production:

1. Generate a new P-256 key and keep the private key off the shop PCs.
2. Set `SHAMM_META_SIGNING_KEY` to the private-key PEM path, or place the PEM at `%ProgramData%\ShammMaster\meta-signing.pem`.
3. Replace the public key embedded in `XSeller/Services/PackageSeal.cs`.
4. Do not ship the private key inside X Seller.

The loader checks the environment variable first, then ProgramData, then this marked placeholder beside the encryptor.

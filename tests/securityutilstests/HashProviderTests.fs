module securityutilstests.HashProviderTests

open Xunit
open securityutils

[<Fact>]
let ``Hashes work`` () =
    let provider = PasswordHashProvider()

    let generated = provider.GenerateHashAndSalt("testpassword", 32)
    let generatedAgain = provider.GenerateHash("testpassword", generated.Salt)

    Assert.Equal(generated.Hash, generatedAgain)

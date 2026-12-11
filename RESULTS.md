# Experiment results

Eight provider changes, applied one at a time from `test/main/e0-baseline`. The consumer schema and the recorded contract are not regenerated after a change. Fail means the check reported a problem. Contract phase 1 never contacts the modified provider.

`test/main/e0-baseline` is the starting point. Every check passes there.

## Changes

| ID | Branch | Class | Change |
|----|--------|-------|--------|
| E1 | `test/main/e1-available-quantity-type-change` | Schema | Quantity field type changed from integer to string |
| E2 | `test/main/e2-add-product-warehouse-field` | Schema | New warehouse field added to the product |
| E3 | `test/main/e3-product-id-field-number-change` | Schema | Product identifier moved from field number 1 to 5 |
| E4 | `test/main/e4-remove-product-sku-field` | Schema | Stock-keeping unit field removed |
| E5 | `test/main/e5-rename-rpc-getproduct-to-fetchproduct` | Schema | GetProduct renamed to FetchProduct |
| E6 | `test/main/e6-unknown-product-not-found-to-ok` | Behavior | Unknown identifier returns OK with an empty product |
| E7 | `test/main/e7-reserve-oversell-accepted` | Behavior | Reservation beyond available stock always succeeds |
| E8 | `test/main/e8-non-positive-quantity-allowed` | Behavior | Non-positive quantity is no longer rejected |

For E1, E4, and E5 the provider code is aligned with its own new schema so the provider still builds. That alignment does not repair the contract toward the consumer. For E6, E7, and E8 the provider tests are updated to assert the new behavior, so they pass. A suite that still asserted the previous rule would fail on the same changes.

## Outcomes

| ID | Schema check | Provider tests | Contract phase 1 | Contract phase 2 | Effect visible to the existing consumer |
|----|--------------|----------------|------------------|------------------|-----------------------------------------|
| E1 | Fail | Pass | Pass | Fail | Quantity read as zero under status OK |
| E2 | Pass | Pass | Pass | Pass | None. The added field is ignored |
| E3 | Fail | Pass | Pass | Fail | Product identifier read as an empty string under status OK |
| E4 | Fail | Pass | Pass | Fail | Stock-keeping unit read as an empty string under status OK |
| E5 | Pass | Pass | Pass | Fail | UNIMPLEMENTED on the three recorded calls of the old method |
| E6 | Pass | Pass | Pass | Fail | OK with an empty product where NOT_FOUND was recorded |
| E7 | Pass | Pass | Pass | Fail | Success flag true where false was recorded |
| E8 | Pass | Pass | Pass | Fail | OK where INVALID_ARGUMENT was recorded |

The schema check is `buf breaking .\InventoryService --against .\OrderingService`. Provider tests are `dotnet test CdcGrpcPilot.ProviderTests`. Contract phase 1 is `dotnet test CdcGrpcPilot.ContractTests`. Contract phase 2 is `dotnet test CdcGrpcPilot.ProviderVerificationTests`.


# SubsidiaryLedgerDto


## Properties

Name | Type
------------ | -------------
`meta` | [LedgerMetaDto](LedgerMetaDto.md)
`currencyId` | string
`currencyCode` | string
`currencyName` | string
`accounts` | [Array&lt;SubsidiaryLedgerAccountDto&gt;](SubsidiaryLedgerAccountDto.md)
`activeAccountCodes` | Array&lt;string&gt;

## Example

```typescript
import type { SubsidiaryLedgerDto } from ''

// TODO: Update the object below with actual values
const example = {
  "meta": null,
  "currencyId": null,
  "currencyCode": null,
  "currencyName": null,
  "accounts": null,
  "activeAccountCodes": null,
} satisfies SubsidiaryLedgerDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as SubsidiaryLedgerDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)



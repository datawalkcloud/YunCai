
# FaV2WorkbenchDto


## Properties

Name | Type
------------ | -------------
`period` | number
`moduleEnabled` | boolean
`openingConfirmed` | boolean
`openingStartPeriod` | number
`pendingDocumentCount` | number
`missingWorkloadCount` | number
`toCalculateCount` | number
`toPostAmount` | number
`unreconciledCount` | number
`lastCalculatedAt` | Date
`nextAction` | string

## Example

```typescript
import type { FaV2WorkbenchDto } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "moduleEnabled": null,
  "openingConfirmed": null,
  "openingStartPeriod": null,
  "pendingDocumentCount": null,
  "missingWorkloadCount": null,
  "toCalculateCount": null,
  "toPostAmount": null,
  "unreconciledCount": null,
  "lastCalculatedAt": null,
  "nextAction": null,
} satisfies FaV2WorkbenchDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2WorkbenchDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)



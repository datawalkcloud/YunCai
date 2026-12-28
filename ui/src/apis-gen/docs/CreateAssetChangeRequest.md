
# CreateAssetChangeRequest


## Properties

Name | Type
------------ | -------------
`assetId` | string
`kind` | number
`period` | number
`initiator` | string
`newOriginValue` | number
`newAccumulatedDepreciation` | number
`newDept` | string
`newDeptAssistItemId` | string
`newLocation` | string
`newOccupant` | string
`newMonths` | number
`newMethod` | number
`newTotalWorkload` | number

## Example

```typescript
import type { CreateAssetChangeRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "assetId": null,
  "kind": null,
  "period": null,
  "initiator": null,
  "newOriginValue": null,
  "newAccumulatedDepreciation": null,
  "newDept": null,
  "newDeptAssistItemId": null,
  "newLocation": null,
  "newOccupant": null,
  "newMonths": null,
  "newMethod": null,
  "newTotalWorkload": null,
} satisfies CreateAssetChangeRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as CreateAssetChangeRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)




# FaV2InventoryResolveRequest


## Properties

Name | Type
------------ | -------------
`lineId` | string
`handling` | string
`expectedRevision` | number
`counterAccountId` | string
`targetDeptId` | string
`targetProjectId` | string
`targetLocation` | string
`targetOccupant` | string
`categoryId` | string
`code` | string
`name` | string
`startDate` | Date
`cost` | number
`debitAccountId` | string
`reason` | string

## Example

```typescript
import type { FaV2InventoryResolveRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "lineId": null,
  "handling": null,
  "expectedRevision": null,
  "counterAccountId": null,
  "targetDeptId": null,
  "targetProjectId": null,
  "targetLocation": null,
  "targetOccupant": null,
  "categoryId": null,
  "code": null,
  "name": null,
  "startDate": null,
  "cost": null,
  "debitAccountId": null,
  "reason": null,
} satisfies FaV2InventoryResolveRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2InventoryResolveRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)



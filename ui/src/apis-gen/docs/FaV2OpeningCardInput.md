
# FaV2OpeningCardInput


## Properties

Name | Type
------------ | -------------
`code` | string
`name` | string
`categoryId` | string
`startDate` | Date
`originValue` | number
`accumulated` | number
`impairment` | number
`ytdCharge` | number
`usedMonths` | number
`usedQty` | number
`totalMonths` | number
`residualRate` | number
`method` | number
`debitAccountId` | string
`deptId` | string
`projectId` | string
`location` | string
`manager` | string
`occupant` | string
`sourceRef` | string
`excelRow` | number
`totalQty` | number
`allocations` | [Array&lt;FaV2OpeningAllocationInput&gt;](FaV2OpeningAllocationInput.md)
`model` | string
`acquisitionMethod` | number
`vendorAssistItemId` | string
`remark` | string

## Example

```typescript
import type { FaV2OpeningCardInput } from ''

// TODO: Update the object below with actual values
const example = {
  "code": null,
  "name": null,
  "categoryId": null,
  "startDate": null,
  "originValue": null,
  "accumulated": null,
  "impairment": null,
  "ytdCharge": null,
  "usedMonths": null,
  "usedQty": null,
  "totalMonths": null,
  "residualRate": null,
  "method": null,
  "debitAccountId": null,
  "deptId": null,
  "projectId": null,
  "location": null,
  "manager": null,
  "occupant": null,
  "sourceRef": null,
  "excelRow": null,
  "totalQty": null,
  "allocations": null,
  "model": null,
  "acquisitionMethod": null,
  "vendorAssistItemId": null,
  "remark": null,
} satisfies FaV2OpeningCardInput

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2OpeningCardInput
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)



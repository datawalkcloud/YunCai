
# VoucherTemplateDto


## Properties

Name | Type
------------ | -------------
`id` | string
`name` | string
`type` | number
`typeText` | string
`summary` | string
`direction` | number
`directionText` | string
`summaryKeywords` | string
`goodsKeywords` | string
`partnerKeywords` | string
`typeKeywords` | string
`priority` | number
`isEnabled` | boolean
`lines` | [Array&lt;VoucherTemplateLineDto&gt;](VoucherTemplateLineDto.md)

## Example

```typescript
import type { VoucherTemplateDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "name": null,
  "type": null,
  "typeText": null,
  "summary": null,
  "direction": null,
  "directionText": null,
  "summaryKeywords": null,
  "goodsKeywords": null,
  "partnerKeywords": null,
  "typeKeywords": null,
  "priority": null,
  "isEnabled": null,
  "lines": null,
} satisfies VoucherTemplateDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as VoucherTemplateDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


